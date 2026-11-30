using System.Net.Http.Json;
using FieldEvents.Contracts;

namespace FieldEvents.Agent.Forwarding;

public enum ForwardOutcome
{
    Delivered,
    /// <summary>Server unavailable, timeout, 5xx, 429, auth misconfiguration - retry later, never drop.</summary>
    TransientFailure,
    /// <summary>The server rejected the event itself (400) - retrying the same payload cannot succeed.</summary>
    PermanentFailure
}

public sealed record ForwardResult(ForwardOutcome Outcome, string? Error = null);

public interface ICentralServerClient
{
    Task<ForwardResult> SendAsync(IngestEventRequest request, CancellationToken ct);
}

/// <summary>
/// Agent -> server channel: HTTPS POST of one event, authenticated with the agent's API key.
/// Chosen over a message broker / gRPC: events are small and infrequent, HTTPS passes every firewall and proxy,
/// and durability is already provided by the local outbox. The interface allows swapping to a broker later.
/// </summary>
public sealed class HttpCentralServerClient(HttpClient http) : ICentralServerClient
{
    public async Task<ForwardResult> SendAsync(IngestEventRequest request, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync("api/ingest/events", request, ct);
            if (response.IsSuccessStatusCode)
                return new ForwardResult(ForwardOutcome.Delivered);

            var status = (int)response.StatusCode;
            var body = await response.Content.ReadAsStringAsync(ct);
            var error = $"HTTP {status}: {Truncate(body, 300)}";

            // 401/403 are treated as transient on purpose: they mean the agent key is misconfigured or being rotated.
            // Dropping events because of a config mistake would be data loss; once the key is fixed the backlog drains.
            var transient = status >= 500 || status is 401 or 403 or 408 or 429;
            return new ForwardResult(transient ? ForwardOutcome.TransientFailure : ForwardOutcome.PermanentFailure, error);
        }
        catch (HttpRequestException ex)
        {
            return new ForwardResult(ForwardOutcome.TransientFailure, $"Server unreachable: {ex.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ForwardResult(ForwardOutcome.TransientFailure, "Request timed out");
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
