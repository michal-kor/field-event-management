namespace FieldEvents.Domain;

/// <summary>Immutable record of a single status change (who, when, from, to).</summary>
public class EventStatusHistory
{
    private EventStatusHistory() { } // EF Core

    internal EventStatusHistory(Guid eventId, EventStatus? fromStatus, EventStatus toStatus,
        Guid? changedByUserId, DateTimeOffset changedAt, string? note)
    {
        EventId = eventId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        ChangedByUserId = changedByUserId;
        ChangedAt = changedAt;
        Note = note;
    }

    public long Id { get; private set; }
    public Guid EventId { get; private set; }
    public EventStatus? FromStatus { get; private set; }
    public EventStatus ToStatus { get; private set; }

    /// <summary>Null when the change was made by the system (e.g. event created by the Agent).</summary>
    public Guid? ChangedByUserId { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
    public string? Note { get; private set; }
}

/// <summary>Immutable record of an assignment or a transfer between technicians.</summary>
public class EventAssignment
{
    private EventAssignment() { } // EF Core

    internal EventAssignment(Guid eventId, Guid? fromTechnicianId, Guid toTechnicianId, Guid assignedByUserId, DateTimeOffset assignedAt)
    {
        EventId = eventId;
        FromTechnicianId = fromTechnicianId;
        ToTechnicianId = toTechnicianId;
        AssignedByUserId = assignedByUserId;
        AssignedAt = assignedAt;
    }

    public long Id { get; private set; }
    public Guid EventId { get; private set; }
    public Guid? FromTechnicianId { get; private set; }
    public Guid ToTechnicianId { get; private set; }
    public Guid AssignedByUserId { get; private set; }
    public DateTimeOffset AssignedAt { get; private set; }
}
