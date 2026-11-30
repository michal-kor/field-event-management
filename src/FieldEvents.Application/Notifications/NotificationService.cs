using FieldEvents.Application.Abstractions;
using FieldEvents.Application.Common;
using FieldEvents.Application.Events;
using FieldEvents.Domain;
using Microsoft.Extensions.Logging;

namespace FieldEvents.Application.Notifications;

public interface INotificationService
{
    Task NotifyNewEventAsync(EventSummaryDto ev, CancellationToken ct);
    Task NotifyAssignmentChangedAsync(EventSummaryDto ev, Guid? previousTechnicianId, CancellationToken ct);
    Task NotifyEventUpdatedAsync(EventSummaryDto ev, ActorContext changedBy, CancellationToken ct);
}

/// <summary>
/// Decides HOW each user is notified. This is the single place that knows about the two modes:
///   Mode A (online)  -> real-time message over SignalR, UI updates without refresh.
///   Mode B (offline) -> Web Push notification, shown by the OS even when the browser is closed.
/// Transport details live behind IRealtimeNotifier / IPushNotifier.
///
/// Notifications are best-effort signals. Correctness does not depend on them: the DB is the source
/// of truth, and clients reload their state on (re)connect, so a missed message is never a lost event.
/// </summary>
public sealed class NotificationService(
    IRealtimeNotifier realtime,
    IPushNotifier push,
    IPresenceTracker presence,
    IUserRepository users,
    ILogger<NotificationService> logger) : INotificationService
{
    public async Task NotifyNewEventAsync(EventSummaryDto ev, CancellationToken ct)
    {
        // Mode A: every connected dispatcher is in the "dispatchers" group - one broadcast.
        await realtime.SendToRoleAsync(UserRole.Dispatcher, ClientMethods.EventCreated, ev, ct);

        // Mode B: dispatchers without an open connection get a Web Push notification.
        var dispatchers = await users.ListByRoleAsync(UserRole.Dispatcher, ct);
        var offline = dispatchers.Where(d => !presence.IsOnline(d.Id)).Select(d => d.Id).ToList();
        if (offline.Count > 0)
        {
            await push.SendAsync(offline, new PushMessage(
                Title: $"New event [{ev.Priority}]: {ev.Title}",
                Body: ev.LocationText ?? ev.Description ?? $"Source: {ev.SourceId}",
                Url: $"/dispatcher/events/{ev.Id}",
                Tag: $"event-{ev.Id}"), ct);
        }

        logger.LogInformation("New event {EventId}: real-time to online dispatchers, push to {OfflineCount} offline", ev.Id, offline.Count);
    }

    public async Task NotifyAssignmentChangedAsync(EventSummaryDto ev, Guid? previousTechnicianId, CancellationToken ct)
    {
        if (ev.AssignedTechnicianId is Guid newTechnicianId)
        {
            await NotifyUserAsync(newTechnicianId, ClientMethods.EventAssigned, ev,
                new PushMessage($"Event assigned to you: {ev.Title}", ev.LocationText ?? ev.Description ?? string.Empty,
                    $"/technician/events/{ev.Id}", $"event-{ev.Id}"), ct);
        }

        // Transfer: the previous technician must also know the event left their list.
        if (previousTechnicianId is Guid previous && previous != ev.AssignedTechnicianId)
        {
            await NotifyUserAsync(previous, ClientMethods.EventUnassigned, ev,
                new PushMessage($"Event transferred: {ev.Title}", "This event was transferred to another technician.",
                    "/technician", $"event-{ev.Id}"), ct);
        }

        await realtime.SendToRoleAsync(UserRole.Dispatcher, ClientMethods.EventUpdated, ev, ct);
    }

    public async Task NotifyEventUpdatedAsync(EventSummaryDto ev, ActorContext changedBy, CancellationToken ct)
    {
        // Dispatchers always see updates live (and get a push if a technician reported while they are away - planned).
        await realtime.SendToRoleAsync(UserRole.Dispatcher, ClientMethods.EventUpdated, ev, ct);

        // The assigned technician is notified about changes made by someone else (e.g. dispatcher cancelled it).
        if (ev.AssignedTechnicianId is Guid technicianId && technicianId != changedBy.UserId)
        {
            await NotifyUserAsync(technicianId, ClientMethods.EventUpdated, ev,
                new PushMessage($"Event updated: {ev.Title}", $"Status: {ev.Status}", $"/technician/events/{ev.Id}", $"event-{ev.Id}"), ct);
        }
    }

    /// <summary>The mode switch for a single user: online -> real-time, offline -> push.</summary>
    private Task NotifyUserAsync(Guid userId, string method, object payload, PushMessage pushMessage, CancellationToken ct) =>
        presence.IsOnline(userId)
            ? realtime.SendToUserAsync(userId, method, payload, ct)
            : push.SendAsync([userId], pushMessage, ct);
}
