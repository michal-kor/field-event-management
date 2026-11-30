using FieldEvents.Application.Abstractions;
using FieldEvents.Application.Events;
using FieldEvents.Application.Notifications;
using FieldEvents.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace FieldEvents.Application.Tests;

/// <summary>Verifies the mode switch: online users get real-time messages, offline users get Web Push.</summary>
public class NotificationServiceTests
{
    private readonly FakeRealtime _realtime = new();
    private readonly FakePush _push = new();
    private readonly FakePresence _presence = new();
    private readonly FakeUsers _users = new();

    private NotificationService CreateSut() =>
        new(_realtime, _push, _presence, _users, NullLogger<NotificationService>.Instance);

    private static EventSummaryDto Summary(Guid? technicianId = null) => new(
        Guid.NewGuid(), "Pressure alarm", null, "sensor-north", EventStatus.New, EventPriority.High,
        technicianId, "Pump station 3", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    [Fact]
    public async Task New_event_is_broadcast_in_real_time_and_pushed_only_to_offline_dispatchers()
    {
        var online = _users.Add(UserRole.Dispatcher);
        var offline = _users.Add(UserRole.Dispatcher);
        _presence.Online.Add(online);

        await CreateSut().NotifyNewEventAsync(Summary(), CancellationToken.None);

        Assert.Contains((UserRole.Dispatcher, ClientMethods.EventCreated), _realtime.RoleMessages);
        var pushed = Assert.Single(_push.Sent);
        Assert.Equal(new[] { offline }, pushed.UserIds);
        Assert.StartsWith("/dispatcher/events/", pushed.Message.Url);
    }

    [Fact]
    public async Task No_push_when_all_dispatchers_are_online()
    {
        _presence.Online.Add(_users.Add(UserRole.Dispatcher));

        await CreateSut().NotifyNewEventAsync(Summary(), CancellationToken.None);

        Assert.Empty(_push.Sent);
    }

    [Fact]
    public async Task Assignment_to_offline_technician_is_sent_as_push()
    {
        var technician = _users.Add(UserRole.Technician);

        await CreateSut().NotifyAssignmentChangedAsync(Summary(technician), previousTechnicianId: null, CancellationToken.None);

        var pushed = Assert.Single(_push.Sent);
        Assert.Equal(new[] { technician }, pushed.UserIds);
        Assert.DoesNotContain(_realtime.UserMessages, m => m.UserId == technician);
    }

    [Fact]
    public async Task Transfer_notifies_both_technicians()
    {
        var from = _users.Add(UserRole.Technician);
        var to = _users.Add(UserRole.Technician);
        _presence.Online.Add(from);
        _presence.Online.Add(to);

        await CreateSut().NotifyAssignmentChangedAsync(Summary(to), previousTechnicianId: from, CancellationToken.None);

        Assert.Contains((to, ClientMethods.EventAssigned), _realtime.UserMessages);
        Assert.Contains((from, ClientMethods.EventUnassigned), _realtime.UserMessages);
        Assert.Empty(_push.Sent);
    }

    // ---------------- fakes ----------------

    private sealed class FakeRealtime : IRealtimeNotifier
    {
        public List<(Guid UserId, string Method)> UserMessages { get; } = [];
        public List<(UserRole Role, string Method)> RoleMessages { get; } = [];

        public Task SendToUserAsync(Guid userId, string method, object payload, CancellationToken ct)
        {
            UserMessages.Add((userId, method));
            return Task.CompletedTask;
        }

        public Task SendToRoleAsync(UserRole role, string method, object payload, CancellationToken ct)
        {
            RoleMessages.Add((role, method));
            return Task.CompletedTask;
        }
    }

    private sealed class FakePush : IPushNotifier
    {
        public List<(IReadOnlyCollection<Guid> UserIds, PushMessage Message)> Sent { get; } = [];

        public Task SendAsync(IReadOnlyCollection<Guid> userIds, PushMessage message, CancellationToken ct)
        {
            Sent.Add((userIds, message));
            return Task.CompletedTask;
        }
    }

    private sealed class FakePresence : IPresenceTracker
    {
        public HashSet<Guid> Online { get; } = [];
        public bool UserConnected(Guid userId, string connectionId) => Online.Add(userId);
        public bool UserDisconnected(Guid userId, string connectionId) => Online.Remove(userId);
        public bool IsOnline(Guid userId) => Online.Contains(userId);
    }

    private sealed class FakeUsers : IUserRepository
    {
        private readonly List<User> _users = [];

        public Guid Add(UserRole role)
        {
            var user = User.Create($"user{_users.Count}", $"User {_users.Count}", "hash", role);
            _users.Add(user);
            return user.Id;
        }

        public Task<User?> GetByIdAsync(Guid id, CancellationToken ct) => Task.FromResult(_users.FirstOrDefault(u => u.Id == id));
        public Task<User?> GetByUserNameAsync(string userName, CancellationToken ct) => Task.FromResult(_users.FirstOrDefault(u => u.UserName == userName));
        public Task<IReadOnlyList<User>> ListByRoleAsync(UserRole role, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<User>>(_users.Where(u => u.Role == role).ToList());
        public Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IEnumerable<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(_users.Where(u => ids.Contains(u.Id)).ToDictionary(u => u.Id, u => u.DisplayName));
    }
}
