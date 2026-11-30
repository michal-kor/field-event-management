namespace FieldEvents.Domain;

/// <summary>
/// Single source of truth for the event lifecycle.
///
/// Every legal transition is listed explicitly together with the roles allowed to perform it.
/// Anything not in the table is illegal - there is no way to jump from any state to any state.
///
/// Why a hand-written table and not a library (e.g. Stateless)?
/// The lifecycle has 6 states and ~12 transitions. A static table is easy to read in a code review,
/// trivial to unit-test exhaustively, and keeps the Domain project dependency-free.
/// A library becomes worthwhile when we need hierarchical states, guards with side effects, or
/// runtime-configurable workflows.
/// </summary>
public static class EventStateMachine
{
    private static readonly IReadOnlyDictionary<(EventStatus From, EventStatus To), UserRole[]> Transitions =
        new Dictionary<(EventStatus, EventStatus), UserRole[]>
        {
            // Assignment (performed through FieldEvent.AssignTo, never through ChangeStatus)
            [(EventStatus.New, EventStatus.Assigned)] = [UserRole.Dispatcher],

            // Transfer of an event that is already being handled: back to Assigned for the new technician
            [(EventStatus.InProgress, EventStatus.Assigned)] = [UserRole.Dispatcher],
            [(EventStatus.WaitingForInfo, EventStatus.Assigned)] = [UserRole.Dispatcher],

            // Technician workflow
            [(EventStatus.Assigned, EventStatus.InProgress)] = [UserRole.Technician],
            [(EventStatus.InProgress, EventStatus.WaitingForInfo)] = [UserRole.Technician],
            [(EventStatus.WaitingForInfo, EventStatus.InProgress)] = [UserRole.Technician],

            // Closing
            [(EventStatus.InProgress, EventStatus.Completed)] = [UserRole.Technician, UserRole.Dispatcher],
            [(EventStatus.WaitingForInfo, EventStatus.Completed)] = [UserRole.Dispatcher],

            // Cancelling - dispatcher only, from any non-terminal state
            [(EventStatus.New, EventStatus.Cancelled)] = [UserRole.Dispatcher],
            [(EventStatus.Assigned, EventStatus.Cancelled)] = [UserRole.Dispatcher],
            [(EventStatus.InProgress, EventStatus.Cancelled)] = [UserRole.Dispatcher],
            [(EventStatus.WaitingForInfo, EventStatus.Cancelled)] = [UserRole.Dispatcher],
        };

    public static bool IsTerminal(EventStatus status) =>
        status is EventStatus.Completed or EventStatus.Cancelled;

    /// <summary>True if the transition exists in the lifecycle (regardless of who performs it).</summary>
    public static bool TransitionExists(EventStatus from, EventStatus to) =>
        Transitions.ContainsKey((from, to));

    /// <summary>True if the transition exists and the role is allowed to perform it.</summary>
    public static bool CanTransition(EventStatus from, EventStatus to, UserRole role) =>
        Transitions.TryGetValue((from, to), out var roles) && roles.Contains(role);

    /// <summary>Throws a specific exception explaining why the transition is rejected.</summary>
    public static void EnsureCanTransition(EventStatus from, EventStatus to, UserRole role)
    {
        if (!Transitions.TryGetValue((from, to), out var roles))
            throw new InvalidStateTransitionException(from, to);

        if (!roles.Contains(role))
            throw new TransitionForbiddenException($"Role '{role}' cannot move an event from '{from}' to '{to}'.");
    }

    /// <summary>
    /// Status changes the given role can request from the current state.
    /// 'Assigned' is excluded because it requires a technician and goes through AssignTo.
    /// Used by the API to tell the UI which buttons to show.
    /// </summary>
    public static IReadOnlyList<EventStatus> GetAvailableStatusChanges(EventStatus from, UserRole role) =>
        Transitions
            .Where(t => t.Key.From == from && t.Key.To != EventStatus.Assigned && t.Value.Contains(role))
            .Select(t => t.Key.To)
            .OrderBy(s => s)
            .ToList();
}
