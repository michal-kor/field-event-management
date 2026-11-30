namespace FieldEvents.Domain;

/// <summary>A business rule was violated.</summary>
public class DomainException(string message) : Exception(message);

/// <summary>The requested transition does not exist in the state machine (e.g. New -> Completed).</summary>
public sealed class InvalidStateTransitionException(EventStatus from, EventStatus to)
    : DomainException($"Transition from '{from}' to '{to}' is not allowed.")
{
    public EventStatus From { get; } = from;
    public EventStatus To { get; } = to;
}

/// <summary>The transition exists, but the acting user is not allowed to perform it.</summary>
public sealed class TransitionForbiddenException(string message) : DomainException(message);
