namespace FieldEvents.Contracts;

/// <summary>
/// Size limits of the canonical event. Events are small text messages by design
/// (no files / images), so the Agent rejects oversized payloads early.
/// </summary>
public static class EventLimits
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;
    public const int LocationMaxLength = 300;
    public const int ExternalIdMaxLength = 100;
    public const int SourceIdMaxLength = 64;
}

public static class AgentHeaders
{
    /// <summary>Header carrying the Agent's credential when calling the central server.</summary>
    public const string ApiKey = "X-Agent-Key";
}
