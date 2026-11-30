using FieldEvents.Application.Abstractions;
using FieldEvents.Application.Common;
using FieldEvents.Application.Notifications;
using FieldEvents.Contracts;
using FieldEvents.Domain;
using Microsoft.Extensions.Logging;

namespace FieldEvents.Application.Events;

public interface IEventIngestionService
{
    Task<IngestEventResponse> IngestAsync(IngestEventRequest request, CancellationToken ct);
}

/// <summary>
/// E2E flow, server side: Agent -> [this service] -> DB -> real-time notification to dispatchers.
/// </summary>
public sealed class EventIngestionService(
    IEventRepository events,
    INotificationService notifications,
    TimeProvider clock,
    ILogger<EventIngestionService> logger) : IEventIngestionService
{
    public async Task<IngestEventResponse> IngestAsync(IngestEventRequest request, CancellationToken ct)
    {
        // The Agent validates too, but the server never trusts its callers (and a DB truncation error
        // would surface as a 500, which the Agent would retry forever instead of dead-lettering).
        Validate(request);

        var fieldEvent = FieldEvent.CreateFromSource(
            request.EventId,
            request.SourceId,
            request.ExternalId,
            request.Title,
            request.Description,
            request.LocationText,
            request.Latitude,
            request.Longitude,
            ParsePriority(request.Priority),
            request.OccurredAt,
            clock.GetUtcNow());

        // 1. Persist first. The DB is the source of truth; notifications are derived from it.
        var added = await events.TryAddAsync(fieldEvent, ct);
        if (!added)
        {
            // The Agent retried an event we already stored (e.g. our previous response was lost).
            // Acknowledge it so the Agent removes it from its outbox, but do not notify twice.
            logger.LogInformation("Duplicate event {EventId} from source {SourceId} ignored", request.EventId, request.SourceId);
            return new IngestEventResponse(request.EventId, Duplicate: true);
        }

        logger.LogInformation("Event {EventId} '{Title}' stored (source {SourceId})", fieldEvent.Id, fieldEvent.Title, fieldEvent.SourceId);

        // 2. Notify. A notification failure must NOT fail the ingestion: the event is already stored,
        //    and dispatchers will see it on their next list load / reconnect.
        //    CancellationToken.None: if the Agent's HTTP request is aborted after the save, we still notify.
        try
        {
            await notifications.NotifyNewEventAsync(fieldEvent.ToSummary(), CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Event {EventId} stored but notifying dispatchers failed", fieldEvent.Id);
        }

        return new IngestEventResponse(fieldEvent.Id, Duplicate: false);
    }

    private static void Validate(IngestEventRequest r)
    {
        if (r.EventId == Guid.Empty) throw new ValidationException("EventId is required.");
        if (string.IsNullOrWhiteSpace(r.SourceId) || r.SourceId.Length > EventLimits.SourceIdMaxLength)
            throw new ValidationException("SourceId is missing or too long.");
        if (r.Title?.Length > EventLimits.TitleMaxLength) throw new ValidationException("Title is too long.");
        if (r.Description?.Length > EventLimits.DescriptionMaxLength) throw new ValidationException("Description is too long.");
        if (r.LocationText?.Length > EventLimits.LocationMaxLength) throw new ValidationException("Location is too long.");
        if (r.ExternalId?.Length > EventLimits.ExternalIdMaxLength) throw new ValidationException("ExternalId is too long.");
    }

    private static EventPriority ParsePriority(string? value) =>
        Enum.TryParse<EventPriority>(value, ignoreCase: true, out var priority) && Enum.IsDefined(priority)
            ? priority
            : EventPriority.Medium;
}
