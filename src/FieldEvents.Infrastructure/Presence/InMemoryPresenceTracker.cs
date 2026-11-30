using FieldEvents.Application.Abstractions;

namespace FieldEvents.Infrastructure.Presence;

/// <summary>
/// Connection-count based presence: a user is online while they hold at least one SignalR connection.
///
/// Limitation (by design for this assignment): state is per server instance and lost on restart.
/// Clients reconnect automatically after a restart, so presence rebuilds itself within seconds.
/// For scale-out (several API instances) this moves to Redis (connection sets with TTL),
/// together with the SignalR Redis backplane - only this class changes.
/// </summary>
internal sealed class InMemoryPresenceTracker : IPresenceTracker
{
    private readonly Dictionary<Guid, HashSet<string>> _connections = new();
    private readonly object _sync = new();

    public bool UserConnected(Guid userId, string connectionId)
    {
        lock (_sync)
        {
            if (!_connections.TryGetValue(userId, out var set))
            {
                set = [];
                _connections[userId] = set;
            }
            set.Add(connectionId);
            return set.Count == 1;
        }
    }

    public bool UserDisconnected(Guid userId, string connectionId)
    {
        lock (_sync)
        {
            if (!_connections.TryGetValue(userId, out var set))
                return false;

            set.Remove(connectionId);
            if (set.Count > 0)
                return false;

            _connections.Remove(userId);
            return true;
        }
    }

    public bool IsOnline(Guid userId)
    {
        lock (_sync)
        {
            return _connections.ContainsKey(userId);
        }
    }
}
