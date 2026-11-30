using FieldEvents.Application.Abstractions;
using FieldEvents.Application.Common;
using FieldEvents.Domain;

namespace FieldEvents.Application.Events;

public interface IEventQueryService
{
    /// <summary>Dispatcher: all active events. Technician: only active events assigned to them.</summary>
    Task<IReadOnlyList<EventSummaryDto>> ListForActorAsync(ActorContext actor, CancellationToken ct);

    Task<EventDetailsDto> GetDetailsAsync(Guid eventId, ActorContext actor, CancellationToken ct);

    Task<IReadOnlyList<TechnicianDto>> ListTechniciansAsync(CancellationToken ct);
}

public sealed class EventQueryService(
    IEventRepository events,
    IUserRepository users,
    IPresenceTracker presence) : IEventQueryService
{
    public async Task<IReadOnlyList<EventSummaryDto>> ListForActorAsync(ActorContext actor, CancellationToken ct)
    {
        // Data separation is enforced here, on the server - the client only receives what it may see.
        var list = actor.Role == UserRole.Dispatcher
            ? await events.ListActiveAsync(ct)
            : await events.ListActiveByTechnicianAsync(actor.UserId, ct);

        return list.Select(e => e.ToSummary()).ToList();
    }

    public async Task<EventDetailsDto> GetDetailsAsync(Guid eventId, ActorContext actor, CancellationToken ct)
    {
        var ev = await events.GetAsync(eventId, includeHistory: true, ct)
                 ?? throw new NotFoundException($"Event {eventId} was not found.");

        if (actor.Role == UserRole.Technician && ev.AssignedTechnicianId != actor.UserId)
            throw new ForbiddenAccessException("This event is not assigned to you.");

        var userIds = ev.StatusHistory.Where(h => h.ChangedByUserId.HasValue).Select(h => h.ChangedByUserId!.Value)
            .Concat(ev.Assignments.SelectMany(a => new[] { a.ToTechnicianId, a.AssignedByUserId }))
            .Concat(ev.Assignments.Where(a => a.FromTechnicianId.HasValue).Select(a => a.FromTechnicianId!.Value))
            .Concat(ev.AssignedTechnicianId.HasValue ? new[] { ev.AssignedTechnicianId.Value } : Array.Empty<Guid>())
            .Distinct()
            .ToList();
        var names = await users.GetDisplayNamesAsync(userIds, ct);
        string NameOf(Guid? id) => id.HasValue && names.TryGetValue(id.Value, out var n) ? n : "System";

        var history = ev.StatusHistory
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .Select(h => new StatusHistoryDto(h.FromStatus, h.ToStatus, h.ChangedByUserId, NameOf(h.ChangedByUserId), h.ChangedAt, h.Note))
            .ToList();

        var assignments = ev.Assignments
            .OrderBy(a => a.AssignedAt).ThenBy(a => a.Id)
            .Select(a => new AssignmentDto(
                a.FromTechnicianId.HasValue ? NameOf(a.FromTechnicianId) : null,
                NameOf(a.ToTechnicianId), NameOf(a.AssignedByUserId), a.AssignedAt))
            .ToList();

        var available = EventStateMachine.GetAvailableStatusChanges(ev.Status, actor.Role);

        return new EventDetailsDto(
            ev.ToSummary(), ev.Latitude, ev.Longitude,
            ev.AssignedTechnicianId.HasValue ? NameOf(ev.AssignedTechnicianId) : null,
            history, assignments, available);
    }

    public async Task<IReadOnlyList<TechnicianDto>> ListTechniciansAsync(CancellationToken ct)
    {
        var technicians = await users.ListByRoleAsync(UserRole.Technician, ct);
        var active = await events.ListActiveAsync(ct);
        var counts = active
            .Where(e => e.AssignedTechnicianId.HasValue)
            .GroupBy(e => e.AssignedTechnicianId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        return technicians
            .Select(t => new TechnicianDto(t.Id, t.DisplayName, presence.IsOnline(t.Id), counts.GetValueOrDefault(t.Id)))
            .OrderByDescending(t => t.IsOnline).ThenBy(t => t.DisplayName)
            .ToList();
    }
}
