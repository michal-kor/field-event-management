namespace FieldEvents.Domain;

public enum EventStatus
{
    /// <summary>Initial state: event entered the system and is not assigned yet.</summary>
    New = 0,
    /// <summary>Assigned to a technician, who has not started working on it.</summary>
    Assigned = 1,
    /// <summary>Intermediate state: technician is working on the event.</summary>
    InProgress = 2,
    /// <summary>Intermediate state: work is paused until more information arrives.</summary>
    WaitingForInfo = 3,
    /// <summary>Terminal: handled and closed.</summary>
    Completed = 4,
    /// <summary>Terminal: cancelled (false alarm, duplicate, no longer relevant).</summary>
    Cancelled = 5
}

public enum EventPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

public enum UserRole
{
    Dispatcher = 1,
    Technician = 2
}

public enum ClaimRequestStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}
