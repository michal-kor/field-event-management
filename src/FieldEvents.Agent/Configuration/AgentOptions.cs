namespace FieldEvents.Agent.Configuration;

public sealed class AgentOptions
{
    public const string SectionName = "Agent";

    public CentralServerOptions CentralServer { get; set; } = new();
    public OutboxOptions Outbox { get; set; } = new();

    /// <summary>Max allowed clock difference for signed source requests (replay protection window).</summary>
    public int SignatureToleranceSeconds { get; set; } = 300;

    /// <summary>
    /// Registered sources. Adding a source = adding an entry here (config is reloaded at runtime, no restart).
    /// A source with a new payload format also needs an IEventNormalizer for its Type.
    /// </summary>
    public List<SourceOptions> Sources { get; set; } = [];
}

public sealed class CentralServerOptions
{
    public string BaseUrl { get; set; } = "https://localhost:7001";
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 10;
}

public sealed class OutboxOptions
{
    public string DatabasePath { get; set; } = "data/outbox.db";
    public int BatchSize { get; set; } = 20;
    public int PollIntervalSeconds { get; set; } = 5;
    /// <summary>
    /// Retry delay grows exponentially up to this cap. Transient failures (server down) are retried forever -
    /// an event is never dropped because the server was unavailable. Only permanent errors go to dead-letter.
    /// </summary>
    public int MaxBackoffSeconds { get; set; } = 60;
}

public sealed class SourceOptions
{
    public string Id { get; set; } = string.Empty;

    /// <summary>Selects the normalizer: Generic, Manual, ExternalSystem, Sensor, ...</summary>
    public string Type { get; set; } = "Generic";

    /// <summary>Per-source shared secret for HMAC signatures. One compromised source does not expose the others.</summary>
    public string Secret { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;
}
