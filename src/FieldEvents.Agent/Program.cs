using FieldEvents.Agent.Configuration;
using FieldEvents.Agent.Forwarding;
using FieldEvents.Agent.Ingestion;
using FieldEvents.Agent.Normalization;
using FieldEvents.Agent.Outbox;
using FieldEvents.Agent.Security;
using FieldEvents.Agent.Sources;
using FieldEvents.Contracts;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Runs as a Windows Service when installed with `sc create` (no-op when started from a console).
builder.Services.AddWindowsService(o => o.ServiceName = "FieldEvents Agent");

// Events are small text messages - anything bigger is rejected before it is read.
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 64 * 1024);

builder.Services.AddOptions<AgentOptions>()
    .Bind(builder.Configuration.GetSection(AgentOptions.SectionName))
    .Validate(o => Uri.TryCreate(o.CentralServer.BaseUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps,
        "Agent:CentralServer:BaseUrl must be an absolute https URL.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.CentralServer.ApiKey), "Agent:CentralServer:ApiKey is required.")
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);

// Sources: registry, authentication, normalizers (one per source type)
builder.Services.AddSingleton<ISourceRegistry, ConfigurationSourceRegistry>();
builder.Services.AddSingleton<ISourceAuthenticator>(sp => new HmacSourceAuthenticator(
    sp.GetRequiredService<TimeProvider>(),
    TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<AgentOptions>>().Value.SignatureToleranceSeconds)));
builder.Services.AddSingleton<IEventNormalizer, GenericEventNormalizer>();
builder.Services.AddSingleton<IEventNormalizer, SensorEventNormalizer>();
builder.Services.AddSingleton<NormalizerResolver>();

// Durable outbox + forwarding
builder.Services.AddSingleton<IOutbox, SqliteOutbox>();
builder.Services.AddSingleton<OutboxSignal>();
builder.Services.AddSingleton<IIngestionPipeline, IngestionPipeline>();
builder.Services.AddHttpClient<ICentralServerClient, HttpCentralServerClient>((sp, http) =>
{
    var server = sp.GetRequiredService<IOptions<AgentOptions>>().Value.CentralServer;
    http.BaseAddress = new Uri(server.BaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(server.TimeoutSeconds);
    http.DefaultRequestHeaders.Add(AgentHeaders.ApiKey, server.ApiKey);
});
builder.Services.AddHostedService<OutboxForwarderService>();

// Pull-based sources (skeleton). Register adapters here, e.g.:
// builder.Services.AddSingleton<IEventSourceAdapter, MqttSensorAdapter>();
builder.Services.AddHostedService<SourceAdaptersHostedService>();

var app = builder.Build();

// Fail fast: every configured source must have a normalizer for its type.
var resolver = app.Services.GetRequiredService<NormalizerResolver>();
var agentOptions = app.Services.GetRequiredService<IOptions<AgentOptions>>().Value;
foreach (var source in agentOptions.Sources.Where(s => !resolver.Supports(s.Type)))
    throw new InvalidOperationException($"Source '{source.Id}' has type '{source.Type}' with no registered normalizer.");

app.MapWebhookEndpoints();
app.MapGet("/health", async (IOutbox outbox, CancellationToken ct) =>
    Results.Ok(new { status = "ok", pendingEvents = await outbox.CountPendingAsync(ct) }));

app.Run();
