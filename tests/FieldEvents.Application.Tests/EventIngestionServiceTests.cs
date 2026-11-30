using FieldEvents.Application.Abstractions;
using FieldEvents.Application.Common;
using FieldEvents.Application.Events;
using FieldEvents.Application.Notifications;
using FieldEvents.Contracts;
using FieldEvents.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace FieldEvents.Application.Tests;

/// <summary>
/// The server side of the E2E flow, tested without a DB or SignalR thanks to the ports (interfaces).
/// Hand-written fakes instead of a mocking library: the fakes are tiny and make the expected behaviour explicit.
/// </summary>
public class EventIngestionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeEventRepository _repository = new();
    private readonly FakeNotificationService _notifications = new();

    private EventIngestionService CreateSut() =>
        new(_repository, _notifications, new FixedTimeProvider(Now), NullLogger<EventIngestionService>.Instance);

    private static IngestEventRequest Request(Guid? id = null, string? priority = "High") => new()
    {
        EventId = id ?? Guid.NewGuid(),
        SourceId = "sensor-north",
        ExternalId = "A-1",
        Title = "Pressure alarm",
        Priority = priority,
        OccurredAt = Now.AddSeconds(-5),
        ReceivedAt = Now.AddSeconds(-4)
    };

    [Fact]
    public async Task New_event_is_stored_in_New_state_and_dispatchers_are_notified()
    {
        var request = Request();

        var result = await CreateSut().IngestAsync(request, CancellationToken.None);

        Assert.False(result.Duplicate);
        var stored = Assert.Single(_repository.Stored);
        Assert.Equal(request.EventId, stored.Id);
        Assert.Equal(EventStatus.New, stored.Status);
        Assert.Equal(EventPriority.High, stored.Priority);
        Assert.Equal(Now, stored.CreatedAt);
        var notified = Assert.Single(_notifications.NewEvents);
        Assert.Equal(request.EventId, notified.Id);
    }

    [Fact]
    public async Task Retried_event_is_acknowledged_as_duplicate_and_not_notified_twice()
    {
        var request = Request();
        var sut = CreateSut();

        await sut.IngestAsync(request, CancellationToken.None);
        var second = await sut.IngestAsync(request, CancellationToken.None);

        Assert.True(second.Duplicate);
        Assert.Single(_repository.Stored);
        Assert.Single(_notifications.NewEvents);
    }

    [Fact]
    public async Task Notification_failure_does_not_fail_ingestion()
    {
        _notifications.ThrowOnNotify = true;

        var result = await CreateSut().IngestAsync(Request(), CancellationToken.None);

        Assert.False(result.Duplicate);
        Assert.Single(_repository.Stored); // the event is safe in the DB; clients reload on reconnect
    }

    [Theory]
    [InlineData(null, EventPriority.Medium)]
    [InlineData("critical", EventPriority.Critical)]
    [InlineData("nonsense", EventPriority.Medium)]
    public async Task Priority_is_parsed_with_a_safe_default(string? priority, EventPriority expected)
    {
        await CreateSut().IngestAsync(Request(priority: priority), CancellationToken.None);
        Assert.Equal(expected, _repository.Stored.Single().Priority);
    }

    // ---------------- fakes ----------------

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeEventRepository : IEventRepository
    {
        public List<FieldEvent> Stored { get; } = [];

        public Task<bool> TryAddAsync(FieldEvent fieldEvent, CancellationToken ct)
        {
            if (Stored.Any(e => e.Id == fieldEvent.Id)) return Task.FromResult(false);
            Stored.Add(fieldEvent);
            return Task.FromResult(true);
        }

        public Task<FieldEvent?> GetAsync(Guid id, bool includeHistory, CancellationToken ct) =>
            Task.FromResult(Stored.FirstOrDefault(e => e.Id == id));
        public Task<IReadOnlyList<FieldEvent>> ListActiveAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FieldEvent>>(Stored);
        public Task<IReadOnlyList<FieldEvent>> ListActiveByTechnicianAsync(Guid technicianId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FieldEvent>>(Stored.Where(e => e.AssignedTechnicianId == technicianId).ToList());
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeNotificationService : INotificationService
    {
        public bool ThrowOnNotify { get; set; }
        public List<EventSummaryDto> NewEvents { get; } = [];

        public Task NotifyNewEventAsync(EventSummaryDto ev, CancellationToken ct)
        {
            if (ThrowOnNotify) throw new InvalidOperationException("SignalR down");
            NewEvents.Add(ev);
            return Task.CompletedTask;
        }

        public Task NotifyAssignmentChangedAsync(EventSummaryDto ev, Guid? previousTechnicianId, CancellationToken ct) => Task.CompletedTask;
        public Task NotifyEventUpdatedAsync(EventSummaryDto ev, ActorContext changedBy, CancellationToken ct) => Task.CompletedTask;
    }
}
