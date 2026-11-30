using FieldEvents.Domain;

namespace FieldEvents.Application.Abstractions;

/// <summary>
/// Mode A - user is connected (browser open): instant push over the open real-time connection.
/// Implemented with SignalR in the API layer.
/// </summary>
public interface IRealtimeNotifier
{
    Task SendToUserAsync(Guid userId, string method, object payload, CancellationToken ct);
    Task SendToRoleAsync(UserRole role, string method, object payload, CancellationToken ct);
}

/// <summary>
/// Mode B - user is not connected (browser closed): OS-level notification through the browser's push service.
/// Implemented with Web Push (VAPID) in the Infrastructure layer.
/// </summary>
public interface IPushNotifier
{
    Task SendAsync(IReadOnlyCollection<Guid> userIds, PushMessage message, CancellationToken ct);
}

/// <param name="Url">Relative app URL opened when the user clicks the notification.</param>
/// <param name="Tag">Notifications with the same tag replace each other instead of stacking.</param>
public sealed record PushMessage(string Title, string Body, string Url, string Tag);

/// <summary>
/// Tracks which users currently hold an open real-time connection.
/// A user may have several connections (tabs / devices); they are online while at least one is open.
/// </summary>
public interface IPresenceTracker
{
    /// <returns>True if this is the user's first connection (user just came online).</returns>
    bool UserConnected(Guid userId, string connectionId);

    /// <returns>True if this was the user's last connection (user just went offline).</returns>
    bool UserDisconnected(Guid userId, string connectionId);

    bool IsOnline(Guid userId);
}

/// <summary>Names of the client-side methods invoked over the real-time channel. Must match the Angular client.</summary>
public static class ClientMethods
{
    public const string EventCreated = "EventCreated";
    public const string EventUpdated = "EventUpdated";
    public const string EventAssigned = "EventAssigned";
    public const string EventUnassigned = "EventUnassigned";
    public const string TechnicianPresenceChanged = "TechnicianPresenceChanged";
}
