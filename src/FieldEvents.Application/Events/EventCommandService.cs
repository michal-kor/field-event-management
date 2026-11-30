using FieldEvents.Application.Abstractions;
using FieldEvents.Application.Common;
using FieldEvents.Application.Notifications;
using FieldEvents.Domain;

namespace FieldEvents.Application.Events;

public interface IEventCommandService
{
    /// <summary>Assign, or transfer if already assigned. Both technicians are notified.</summary>
    Task AssignAsync(Guid eventId, Guid technicianId, ActorContext actor, CancellationToken ct);

    Task ChangeStatusAsync(Guid eventId, ChangeStatusRequest request, ActorContext actor, CancellationToken ct);

    // ---- SKELETON (planned, not implemented in this assignment) ----
    Task ChangePriorityAsync(Guid eventId, ChangePriorityRequest request, ActorContext actor, CancellationToken ct);
    Task RequestClaimAsync(Guid eventId, ActorContext actor, CancellationToken ct);
    Task AddCommentAsync(Guid eventId, AddCommentRequest request, ActorContext actor, CancellationToken ct);
}

/// <summary>
/// Write-side use cases. Pattern for every command:
/// load aggregate -> call a domain method (validates the state machine) -> save -> notify.
/// </summary>
public sealed class EventCommandService(
    IEventRepository events,
    IUserRepository users,
    INotificationService notifications,
    TimeProvider clock) : IEventCommandService
{
    public async Task AssignAsync(Guid eventId, Guid technicianId, ActorContext actor, CancellationToken ct)
    {
        var ev = await LoadAsync(eventId, ct);

        var technician = await users.GetByIdAsync(technicianId, ct);
        if (technician is null || technician.Role != UserRole.Technician || !technician.IsActive)
            throw new ValidationException("Technician not found.");

        // Note: no check of the technician's connection state - assignment is always allowed;
        // the notification layer decides between real-time and push.
        var previousTechnicianId = ev.AssignedTechnicianId;
        ev.AssignTo(technicianId, actor.UserId, actor.Role, clock.GetUtcNow());
        await events.SaveChangesAsync(ct);

        await notifications.NotifyAssignmentChangedAsync(ev.ToSummary(), previousTechnicianId, CancellationToken.None);
    }

    public async Task ChangeStatusAsync(Guid eventId, ChangeStatusRequest request, ActorContext actor, CancellationToken ct)
    {
        var ev = await LoadAsync(eventId, ct);
        ev.ChangeStatus(request.Status, actor.UserId, actor.Role, clock.GetUtcNow(), request.Note);
        await events.SaveChangesAsync(ct);

        await notifications.NotifyEventUpdatedAsync(ev.ToSummary(), actor, CancellationToken.None);
    }

    // ------------------------------------------------------------------
    // SKELETON - the API surface, domain model and DB schema exist; the flows are designed in
    // docs/ARCHITECTURE.md. The API maps NotImplementedException to HTTP 501.
    // ------------------------------------------------------------------

    public Task ChangePriorityAsync(Guid eventId, ChangePriorityRequest request, ActorContext actor, CancellationToken ct)
        => throw new NotImplementedException("Planned: load -> FieldEvent.ChangePriority -> save -> NotifyEventUpdatedAsync.");

    public Task RequestClaimAsync(Guid eventId, ActorContext actor, CancellationToken ct)
        => throw new NotImplementedException("Planned: create ClaimRequest (event must be New) -> notify dispatchers -> dispatcher approves -> AssignTo.");

    public Task AddCommentAsync(Guid eventId, AddCommentRequest request, ActorContext actor, CancellationToken ct)
        => throw new NotImplementedException("Planned: technician of an active event adds EventComment -> notify dispatchers (real-time / push).");

    private async Task<FieldEvent> LoadAsync(Guid eventId, CancellationToken ct) =>
        await events.GetAsync(eventId, includeHistory: false, ct)
        ?? throw new NotFoundException($"Event {eventId} was not found.");
}
