using System.Text.Json;
using FieldEvents.Agent.Configuration;
using FieldEvents.Agent.Normalization;
using FieldEvents.Agent.Outbox;

namespace FieldEvents.Agent.Ingestion;

/// <summary>
/// Common path for every source, whether it pushes to our webhook or is pulled by an adapter:
/// normalize -> validate -> persist to outbox -> wake forwarder.
/// </summary>
public interface IIngestionPipeline
{
    /// <returns>The EventId assigned by the Agent (returned to the source for correlation).</returns>
    Task<Guid> AcceptAsync(SourceOptions source, JsonElement payload, CancellationToken ct);
}

public sealed class IngestionPipeline(
    NormalizerResolver normalizers,
    IOutbox outbox,
    OutboxSignal signal,
    TimeProvider clock,
    ILogger<IngestionPipeline> logger) : IIngestionPipeline
{
    public async Task<Guid> AcceptAsync(SourceOptions source, JsonElement payload, CancellationToken ct)
    {
        var request = normalizers.Resolve(source.Type).Normalize(payload, source, Guid.NewGuid(), clock.GetUtcNow());
        IngestEventValidator.Validate(request);

        await outbox.EnqueueAsync(request, ct);
        signal.Notify();

        logger.LogInformation("Accepted event {EventId} '{Title}' from source {SourceId}", request.EventId, request.Title, source.Id);
        return request.EventId;
    }
}
