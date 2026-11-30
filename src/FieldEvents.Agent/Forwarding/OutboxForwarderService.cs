using FieldEvents.Agent.Configuration;
using FieldEvents.Agent.Outbox;
using Microsoft.Extensions.Options;

namespace FieldEvents.Agent.Forwarding;

/// <summary>
/// Background loop that drains the outbox to the central server.
///
/// Delivery semantics: at-least-once. If the server stored the event but its response was lost,
/// the event is sent again with the SAME EventId and the server recognizes it as a duplicate.
/// Together: effectively-once processing.
/// </summary>
public sealed class OutboxForwarderService(
    IOutbox outbox,
    OutboxSignal signal,
    IServiceScopeFactory scopeFactory,
    IOptions<AgentOptions> options,
    TimeProvider clock,
    ILogger<OutboxForwarderService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value.Outbox;
        logger.LogInformation("Outbox forwarder started -> {Server}", options.Value.CentralServer.BaseUrl);

        while (!stoppingToken.IsCancellationRequested)
        {
            var hasMore = false;
            try
            {
                hasMore = await ForwardBatchAsync(settings, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // E.g. local disk error. Log and keep the loop alive - the service must not die.
                logger.LogError(ex, "Outbox forwarding iteration failed");
            }

            if (!hasMore)
            {
                try
                {
                    // Sleep until a new event is enqueued or the poll interval passes (for scheduled retries).
                    await signal.WaitAsync(TimeSpan.FromSeconds(settings.PollIntervalSeconds), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    /// <returns>True if a full batch was delivered and more items may be waiting.</returns>
    private async Task<bool> ForwardBatchAsync(OutboxOptions settings, CancellationToken ct)
    {
        var items = await outbox.GetDueAsync(settings.BatchSize, clock.GetUtcNow(), ct);
        if (items.Count == 0)
            return false;

        // Typed HttpClient resolved per batch, so handler rotation (DNS changes) works in this long-lived service.
        using var scope = scopeFactory.CreateScope();
        var server = scope.ServiceProvider.GetRequiredService<ICentralServerClient>();

        foreach (var item in items)
        {
            var result = await server.SendAsync(item.Request, ct);
            switch (result.Outcome)
            {
                case ForwardOutcome.Delivered:
                    await outbox.MarkDeliveredAsync(item.Id, ct);
                    logger.LogInformation("Event {EventId} delivered to server", item.Id);
                    break;

                case ForwardOutcome.PermanentFailure:
                    await outbox.MoveToDeadLetterAsync(item.Id, result.Error ?? "Rejected", ct);
                    logger.LogError("Event {EventId} rejected by server, moved to dead-letter: {Error}", item.Id, result.Error);
                    break;

                case ForwardOutcome.TransientFailure:
                    var attempts = item.Attempts + 1;
                    var delay = Backoff(attempts, settings.MaxBackoffSeconds);
                    await outbox.ScheduleRetryAsync(item.Id, attempts, clock.GetUtcNow() + delay, result.Error ?? "Unknown", ct);
                    logger.LogWarning("Event {EventId} not delivered (attempt {Attempt}), retry in {Delay}: {Error}",
                        item.Id, attempts, delay, result.Error);
                    // The server is most likely down - do not hammer it with the rest of the batch.
                    return false;
            }
        }

        return items.Count == settings.BatchSize;
    }

    /// <summary>Exponential backoff (1s, 2s, 4s ... cap) with jitter, so many agents do not retry in lockstep.</summary>
    private static TimeSpan Backoff(int attempts, int maxSeconds)
    {
        var seconds = Math.Min(Math.Pow(2, Math.Min(attempts - 1, 16)), maxSeconds);
        var jitter = Random.Shared.NextDouble() * 0.3 * seconds;
        return TimeSpan.FromSeconds(seconds + jitter);
    }
}
