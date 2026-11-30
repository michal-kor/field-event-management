using System.Text.Json;
using FieldEvents.Agent.Normalization;
using FieldEvents.Agent.Security;
using FieldEvents.Agent.Sources;

namespace FieldEvents.Agent.Ingestion;

/// <summary>
/// How the Agent is exposed to the outside world: one HTTPS webhook, one URL per registered source.
///   POST /ingest/{sourceId}
///   Headers: X-Source-Timestamp, X-Source-Signature
///   Body: JSON in the source's format
/// Responses: 202 Accepted (stored durably, will be forwarded) / 400 invalid payload / 401 not authenticated.
/// </summary>
public static class WebhookEndpoints
{
    public const string TimestampHeader = "X-Source-Timestamp";
    public const string SignatureHeader = "X-Source-Signature";

    public static IEndpointRouteBuilder MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/ingest/{sourceId}", HandleAsync);
        return app;
    }

    private static async Task<IResult> HandleAsync(
        string sourceId,
        HttpRequest request,
        ISourceRegistry sources,
        ISourceAuthenticator authenticator,
        IIngestionPipeline pipeline,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("Webhook");

        // Unknown and disabled sources get the same 401 as a bad signature - no source enumeration.
        var source = sources.Find(sourceId);
        if (source is null || !source.Enabled)
        {
            logger.LogWarning("Rejected request for unknown/disabled source {SourceId}", sourceId);
            return Results.Unauthorized();
        }

        // The signature is computed over the exact raw bytes, so read them before any JSON parsing.
        byte[] body;
        using (var buffer = new MemoryStream())
        {
            await request.Body.CopyToAsync(buffer, ct);
            body = buffer.ToArray();
        }

        var auth = authenticator.Authenticate(
            source,
            request.Headers[TimestampHeader].FirstOrDefault(),
            request.Headers[SignatureHeader].FirstOrDefault(),
            body);
        if (!auth.Succeeded)
        {
            logger.LogWarning("Rejected request from source {SourceId}: {Reason}", sourceId, auth.FailureReason);
            return Results.Unauthorized();
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return Results.BadRequest(new { error = "Body must be valid JSON." });
        }

        using (document)
        {
            try
            {
                var eventId = await pipeline.AcceptAsync(source, document.RootElement, ct);
                return Results.Accepted(value: new { eventId });
            }
            catch (PayloadValidationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }
    }
}
