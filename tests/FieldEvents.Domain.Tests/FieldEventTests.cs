using FieldEvents.Domain;

namespace FieldEvents.Domain.Tests;

/// <summary>Tests of the aggregate: transitions go through the state machine and every change is recorded.</summary>
public class FieldEventTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid DispatcherId = Guid.NewGuid();
    private static readonly Guid TechA = Guid.NewGuid();
    private static readonly Guid TechB = Guid.NewGuid();

    private static FieldEvent NewEvent() => FieldEvent.CreateFromSource(
        Guid.NewGuid(), "sensor-north", "A-1", "Pressure alarm", "desc", "Pump station 3",
        32.08, 34.78, EventPriority.High, T0, T0);

    private static FieldEvent InProgressEventOf(Guid technician)
    {
        var ev = NewEvent();
        ev.AssignTo(technician, DispatcherId, UserRole.Dispatcher, T0.AddMinutes(1));
        ev.ChangeStatus(EventStatus.InProgress, technician, UserRole.Technician, T0.AddMinutes(2));
        return ev;
    }

    [Fact]
    public void New_event_starts_in_New_with_initial_history_entry()
    {
        var ev = NewEvent();

        Assert.Equal(EventStatus.New, ev.Status);
        Assert.Null(ev.AssignedTechnicianId);
        var entry = Assert.Single(ev.StatusHistory);
        Assert.Null(entry.FromStatus);
        Assert.Equal(EventStatus.New, entry.ToStatus);
        Assert.Null(entry.ChangedByUserId); // created by the system
        Assert.Equal(T0, entry.ChangedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Event_without_title_is_rejected(string title)
    {
        Assert.Throws<DomainException>(() => FieldEvent.CreateFromSource(
            Guid.NewGuid(), "src", null, title, null, null, null, null, EventPriority.Low, T0, T0));
    }

    [Fact]
    public void Assigning_records_status_change_with_user_and_timestamp()
    {
        var ev = NewEvent();
        var at = T0.AddMinutes(5);

        ev.AssignTo(TechA, DispatcherId, UserRole.Dispatcher, at);

        Assert.Equal(EventStatus.Assigned, ev.Status);
        Assert.Equal(TechA, ev.AssignedTechnicianId);
        var last = ev.StatusHistory.Last();
        Assert.Equal(EventStatus.New, last.FromStatus);
        Assert.Equal(EventStatus.Assigned, last.ToStatus);
        Assert.Equal(DispatcherId, last.ChangedByUserId);
        Assert.Equal(at, last.ChangedAt);
        var assignment = Assert.Single(ev.Assignments);
        Assert.Null(assignment.FromTechnicianId);
        Assert.Equal(TechA, assignment.ToTechnicianId);
    }

    [Fact]
    public void Full_happy_path_is_recorded_in_order()
    {
        var ev = InProgressEventOf(TechA);
        ev.ChangeStatus(EventStatus.WaitingForInfo, TechA, UserRole.Technician, T0.AddMinutes(3), "Waiting for spare part");
        ev.ChangeStatus(EventStatus.InProgress, TechA, UserRole.Technician, T0.AddMinutes(4));
        ev.ChangeStatus(EventStatus.Completed, TechA, UserRole.Technician, T0.AddMinutes(5));

        Assert.Equal(
            new[] { EventStatus.New, EventStatus.Assigned, EventStatus.InProgress, EventStatus.WaitingForInfo, EventStatus.InProgress, EventStatus.Completed },
            ev.StatusHistory.Select(h => h.ToStatus));
        Assert.Equal("Waiting for spare part", ev.StatusHistory.ElementAt(3).Note);
        Assert.True(ev.IsTerminal);
    }

    [Fact]
    public void Illegal_transition_does_not_change_state_or_history()
    {
        var ev = NewEvent();

        Assert.Throws<InvalidStateTransitionException>(() =>
            ev.ChangeStatus(EventStatus.Completed, DispatcherId, UserRole.Dispatcher, T0.AddMinutes(1)));

        Assert.Equal(EventStatus.New, ev.Status);
        Assert.Single(ev.StatusHistory);
    }

    [Fact]
    public void Technician_cannot_update_event_assigned_to_someone_else()
    {
        var ev = NewEvent();
        ev.AssignTo(TechA, DispatcherId, UserRole.Dispatcher, T0);

        Assert.Throws<TransitionForbiddenException>(() =>
            ev.ChangeStatus(EventStatus.InProgress, TechB, UserRole.Technician, T0.AddMinutes(1)));
        Assert.Equal(EventStatus.Assigned, ev.Status);
    }

    [Fact]
    public void Status_cannot_be_set_to_Assigned_directly()
    {
        var ev = NewEvent();
        Assert.Throws<DomainException>(() =>
            ev.ChangeStatus(EventStatus.Assigned, DispatcherId, UserRole.Dispatcher, T0));
    }

    [Fact]
    public void Only_dispatcher_can_assign()
    {
        var ev = NewEvent();
        Assert.Throws<TransitionForbiddenException>(() => ev.AssignTo(TechA, TechA, UserRole.Technician, T0));
    }

    [Fact]
    public void Transfer_of_assigned_event_keeps_status_and_records_both_technicians()
    {
        var ev = NewEvent();
        ev.AssignTo(TechA, DispatcherId, UserRole.Dispatcher, T0);
        var historyCount = ev.StatusHistory.Count;

        ev.AssignTo(TechB, DispatcherId, UserRole.Dispatcher, T0.AddMinutes(1));

        Assert.Equal(EventStatus.Assigned, ev.Status);
        Assert.Equal(TechB, ev.AssignedTechnicianId);
        Assert.Equal(historyCount, ev.StatusHistory.Count); // no fake Assigned -> Assigned entry
        var transfer = ev.Assignments.Last();
        Assert.Equal(TechA, transfer.FromTechnicianId);
        Assert.Equal(TechB, transfer.ToTechnicianId);
    }

    [Fact]
    public void Transfer_of_in_progress_event_returns_it_to_Assigned_for_the_new_technician()
    {
        var ev = InProgressEventOf(TechA);

        ev.AssignTo(TechB, DispatcherId, UserRole.Dispatcher, T0.AddMinutes(10));

        Assert.Equal(EventStatus.Assigned, ev.Status);
        Assert.Equal(TechB, ev.AssignedTechnicianId);
        Assert.Equal(EventStatus.InProgress, ev.StatusHistory.Last().FromStatus);
    }

    [Fact]
    public void Assigning_to_the_same_technician_is_rejected()
    {
        var ev = NewEvent();
        ev.AssignTo(TechA, DispatcherId, UserRole.Dispatcher, T0);
        Assert.Throws<DomainException>(() => ev.AssignTo(TechA, DispatcherId, UserRole.Dispatcher, T0));
    }

    [Theory]
    [InlineData(EventStatus.Completed)]
    [InlineData(EventStatus.Cancelled)]
    public void Closed_event_cannot_be_assigned_or_changed(EventStatus terminal)
    {
        var ev = InProgressEventOf(TechA);
        ev.ChangeStatus(terminal, DispatcherId, UserRole.Dispatcher, T0.AddMinutes(10));

        Assert.Throws<InvalidStateTransitionException>(() => ev.AssignTo(TechB, DispatcherId, UserRole.Dispatcher, T0.AddMinutes(11)));
        Assert.Throws<InvalidStateTransitionException>(() => ev.ChangeStatus(EventStatus.InProgress, DispatcherId, UserRole.Dispatcher, T0.AddMinutes(11)));
    }
}
