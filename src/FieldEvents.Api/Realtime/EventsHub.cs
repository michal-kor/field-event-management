using FieldEvents.Api.Auth;
using FieldEvents.Application.Abstractions;
using FieldEvents.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace FieldEvents.Api.Realtime;

/// <summary>
/// Real-time channel (Mode A). Server -> client only: all client actions go through the REST API,
/// so authorization, validation and the state machine are enforced in one place.
///
/// Connection lifecycle drives presence: the server knows a user is "online" exactly while
/// they hold an open hub connection - no client-side "I'm online" flag that could lie or go stale.
/// </summary>
[Authorize]
public sealed class EventsHub(IPresenceTracker presence, ILogger<EventsHub> logger) : Hub
{
    public static string RoleGroup(UserRole role) => $"role:{role}";

    public override async Task OnConnectedAsync()
    {
        var actor = Context.User!.ToActor();
        await Groups.AddToGroupAsync(Context.ConnectionId, RoleGroup(actor.Role));

        var cameOnline = presence.UserConnected(actor.UserId, Context.ConnectionId);
        logger.LogInformation("User {UserId} ({Role}) connected, first connection: {CameOnline}", actor.UserId, actor.Role, cameOnline);

        if (cameOnline && actor.Role == UserRole.Technician)
            await NotifyPresenceAsync(actor.UserId, isOnline: true);

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var actor = Context.User!.ToActor();
        var wentOffline = presence.UserDisconnected(actor.UserId, Context.ConnectionId);
        logger.LogInformation("User {UserId} disconnected, last connection: {WentOffline}", actor.UserId, wentOffline);

        if (wentOffline && actor.Role == UserRole.Technician)
            await NotifyPresenceAsync(actor.UserId, isOnline: false);

        await base.OnDisconnectedAsync(exception);
    }

    private Task NotifyPresenceAsync(Guid technicianId, bool isOnline) =>
        Clients.Group(RoleGroup(UserRole.Dispatcher))
            .SendAsync(ClientMethods.TechnicianPresenceChanged, new { technicianId, isOnline });
}

/// <summary>Adapter: Application's IRealtimeNotifier implemented with SignalR.</summary>
public sealed class SignalRRealtimeNotifier(IHubContext<EventsHub> hub) : IRealtimeNotifier
{
    public Task SendToUserAsync(Guid userId, string method, object payload, CancellationToken ct) =>
        hub.Clients.User(userId.ToString()).SendAsync(method, payload, ct);

    public Task SendToRoleAsync(UserRole role, string method, object payload, CancellationToken ct) =>
        hub.Clients.Group(EventsHub.RoleGroup(role)).SendAsync(method, payload, ct);
}
