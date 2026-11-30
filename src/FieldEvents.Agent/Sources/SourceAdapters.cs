using FieldEvents.Agent.Ingestion;

namespace FieldEvents.Agent.Sources;

/// <summary>
/// SKELETON - extension point for sources that cannot call our webhook and must be PULLED
/// (e.g. MQTT broker of the sensor network, polling a legacy system's REST API / DB table, reading a serial port).
/// An adapter connects with its own credentials and feeds payloads into the same IIngestionPipeline as the webhook,
/// so normalization, outbox and forwarding are shared.
/// </summary>
public interface IEventSourceAdapter
{
    string SourceId { get; }
    Task RunAsync(IIngestionPipeline pipeline, CancellationToken ct);
}

/// <summary>Runs all registered adapters and restarts any adapter that crashes (with a delay).</summary>
public sealed class SourceAdaptersHostedService(
    IEnumerable<IEventSourceAdapter> adapters,
    IIngestionPipeline pipeline,
    ILogger<SourceAdaptersHostedService> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var list = adapters.ToList();
        logger.LogInformation("Starting {Count} pull-based source adapter(s)", list.Count);
        return Task.WhenAll(list.Select(a => RunWithRestartAsync(a, stoppingToken)));
    }

    private async Task RunWithRestartAsync(IEventSourceAdapter adapter, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await adapter.RunAsync(pipeline, ct);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Source adapter {SourceId} crashed - restarting in 10s", adapter.SourceId);
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }
}

/// <summary>
/// SKELETON example (not registered by default). Planned implementation:
/// subscribe to "sensors/+/alarms" on the sensor MQTT broker over TLS with a client certificate,
/// and call pipeline.AcceptAsync(source, payload) for every message.
/// </summary>
public sealed class MqttSensorAdapter(ILogger<MqttSensorAdapter> logger) : IEventSourceAdapter
{
    public string SourceId => "sensor-mqtt";

    public Task RunAsync(IIngestionPipeline pipeline, CancellationToken ct)
    {
        logger.LogInformation("MQTT sensor adapter is a skeleton - not connected.");
        return Task.CompletedTask;
    }
}
