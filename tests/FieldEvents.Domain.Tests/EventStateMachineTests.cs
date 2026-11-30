using FieldEvents.Domain;
using static FieldEvents.Domain.EventStatus;
using static FieldEvents.Domain.UserRole;

namespace FieldEvents.Domain.Tests;

/// <summary>Tests of the transition table itself: what is allowed, what is not, and for whom.</summary>
public class EventStateMachineTests
{
    public static readonly TheoryData<EventStatus, EventStatus, UserRole> AllowedTransitions = new()
    {
        { New, Assigned, Dispatcher },
        { New, Cancelled, Dispatcher },
        { Assigned, InProgress, Technician },
        { Assigned, Cancelled, Dispatcher },
        { InProgress, WaitingForInfo, Technician },
        { InProgress, Completed, Technician },
        { InProgress, Completed, Dispatcher },
        { InProgress, Assigned, Dispatcher },
        { InProgress, Cancelled, Dispatcher },
        { WaitingForInfo, InProgress, Technician },
        { WaitingForInfo, Completed, Dispatcher },
        { WaitingForInfo, Assigned, Dispatcher },
        { WaitingForInfo, Cancelled, Dispatcher },
    };

    [Theory]
    [MemberData(nameof(AllowedTransitions))]
    public void Allowed_transition_is_accepted(EventStatus from, EventStatus to, UserRole role)
    {
        Assert.True(EventStateMachine.CanTransition(from, to, role));
        EventStateMachine.EnsureCanTransition(from, to, role); // does not throw
    }

    [Theory]
    [InlineData(New, InProgress)]       // must be assigned first
    [InlineData(New, Completed)]        // cannot skip the work
    [InlineData(New, WaitingForInfo)]
    [InlineData(Assigned, Completed)]   // must start working first
    [InlineData(Assigned, WaitingForInfo)]
    [InlineData(Assigned, New)]
    [InlineData(InProgress, New)]
    [InlineData(Completed, InProgress)] // terminal
    [InlineData(Completed, New)]
    [InlineData(Cancelled, New)]        // terminal
    [InlineData(Cancelled, Assigned)]
    public void Transition_not_in_lifecycle_is_rejected_for_every_role(EventStatus from, EventStatus to)
    {
        foreach (var role in Enum.GetValues<UserRole>())
        {
            Assert.False(EventStateMachine.CanTransition(from, to, role));
            var ex = Assert.Throws<InvalidStateTransitionException>(() => EventStateMachine.EnsureCanTransition(from, to, role));
            Assert.Equal(from, ex.From);
            Assert.Equal(to, ex.To);
        }
    }

    [Theory]
    [InlineData(Assigned, InProgress, Dispatcher)]  // only the technician starts work
    [InlineData(InProgress, WaitingForInfo, Dispatcher)]
    [InlineData(New, Cancelled, Technician)]        // only the dispatcher cancels
    [InlineData(InProgress, Cancelled, Technician)]
    [InlineData(New, Assigned, Technician)]         // technicians request a claim, they do not self-assign
    [InlineData(WaitingForInfo, Completed, Technician)]
    public void Existing_transition_is_forbidden_for_wrong_role(EventStatus from, EventStatus to, UserRole role)
    {
        Assert.True(EventStateMachine.TransitionExists(from, to));
        Assert.False(EventStateMachine.CanTransition(from, to, role));
        Assert.Throws<TransitionForbiddenException>(() => EventStateMachine.EnsureCanTransition(from, to, role));
    }

    [Theory]
    [InlineData(Completed)]
    [InlineData(Cancelled)]
    public void Terminal_states_have_no_outgoing_transitions(EventStatus terminal)
    {
        Assert.True(EventStateMachine.IsTerminal(terminal));
        foreach (var to in Enum.GetValues<EventStatus>())
            Assert.False(EventStateMachine.TransitionExists(terminal, to));
    }

    [Fact]
    public void Every_non_terminal_state_can_be_cancelled_by_dispatcher()
    {
        foreach (var status in Enum.GetValues<EventStatus>().Where(s => !EventStateMachine.IsTerminal(s)))
            Assert.True(EventStateMachine.CanTransition(status, Cancelled, Dispatcher));
    }

    [Fact]
    public void No_state_transitions_to_itself()
    {
        foreach (var status in Enum.GetValues<EventStatus>())
            Assert.False(EventStateMachine.TransitionExists(status, status));
    }

    [Fact]
    public void Available_status_changes_never_include_Assigned()
    {
        foreach (var status in Enum.GetValues<EventStatus>())
            foreach (var role in Enum.GetValues<UserRole>())
                Assert.DoesNotContain(Assigned, EventStateMachine.GetAvailableStatusChanges(status, role));
    }

    [Fact]
    public void Available_status_changes_for_technician_in_progress()
    {
        var available = EventStateMachine.GetAvailableStatusChanges(InProgress, Technician);
        Assert.Equal(new[] { WaitingForInfo, Completed }, available);
    }
}
