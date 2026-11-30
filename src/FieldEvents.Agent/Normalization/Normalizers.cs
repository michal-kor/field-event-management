using System.Globalization;
using System.Text.Json;
using FieldEvents.Agent.Configuration;
using FieldEvents.Contracts;

namespace FieldEvents.Agent.Normalization;

/// <summary>The source payload is invalid. Returned to the source as HTTP 400 (the source should fix and resend).</summary>
public sealed class PayloadValidationException(string message) : Exception(message);

/// <summary>
/// Strategy per source type: translates a source-specific payload into the canonical IngestEventRequest.
/// To connect a source with a new format: implement this interface, register it in DI, add the source to config.
/// Nothing else in the Agent or the server changes (Open/Closed principle).
/// </summary>
public interface IEventNormalizer
{
    IReadOnlyCollection<string> SupportedSourceTypes { get; }
    IngestEventRequest Normalize(JsonElement payload, SourceOptions source, Guid eventId, DateTimeOffset receivedAt);
}

/// <summary>Payload already in the canonical shape (manual reports, external systems that integrate with our format).</summary>
public sealed class GenericEventNormalizer : IEventNormalizer
{
    public IReadOnlyCollection<string> SupportedSourceTypes { get; } = ["Generic", "Manual", "ExternalSystem"];

    public IngestEventRequest Normalize(JsonElement payload, SourceOptions source, Guid eventId, DateTimeOffset receivedAt)
    {
        payload.EnsureObject();
        return new IngestEventRequest
        {
            EventId = eventId,
            SourceId = source.Id,
            ExternalId = payload.GetOptionalString("externalId"),
            Title = payload.GetOptionalString("title") ?? throw new PayloadValidationException("'title' is required."),
            Description = payload.GetOptionalString("description"),
            LocationText = payload.GetOptionalString("location"),
            Latitude = payload.GetOptionalDouble("latitude"),
            Longitude = payload.GetOptionalDouble("longitude"),
            Priority = payload.GetOptionalString("priority"),
            OccurredAt = payload.GetOptionalDateTimeOffset("occurredAt") ?? receivedAt,
            ReceivedAt = receivedAt
        };
    }
}

/// <summary>
/// Example of a source-specific format: a sensor reports a measurement that crossed a threshold.
/// { "alarmId": "A-991", "sensorId": "S-17", "measurement": "Pressure", "value": 9.4, "threshold": 7.5,
///   "unit": "bar", "site": "Pump station 3", "lat": 32.08, "lng": 34.78, "timestamp": "2026-11-26T08:00:00Z" }
/// </summary>
public sealed class SensorEventNormalizer : IEventNormalizer
{
    public IReadOnlyCollection<string> SupportedSourceTypes { get; } = ["Sensor"];

    public IngestEventRequest Normalize(JsonElement payload, SourceOptions source, Guid eventId, DateTimeOffset receivedAt)
    {
        payload.EnsureObject();
        var sensorId = payload.GetOptionalString("sensorId") ?? throw new PayloadValidationException("'sensorId' is required.");
        var measurement = payload.GetOptionalString("measurement") ?? "Measurement";
        var value = payload.GetOptionalDouble("value") ?? throw new PayloadValidationException("'value' is required.");
        var threshold = payload.GetOptionalDouble("threshold");
        var unit = payload.GetOptionalString("unit") ?? string.Empty;

        // Business rule of this source: 20% above threshold is critical.
        var priority = threshold is double t && value >= t * 1.2 ? "Critical" : "High";

        return new IngestEventRequest
        {
            EventId = eventId,
            SourceId = source.Id,
            ExternalId = payload.GetOptionalString("alarmId"),
            Title = $"{measurement} alarm - sensor {sensorId}",
            Description = threshold is null
                ? $"Value {value.ToString(CultureInfo.InvariantCulture)}{unit}"
                : $"Value {value.ToString(CultureInfo.InvariantCulture)}{unit} exceeded threshold {threshold.Value.ToString(CultureInfo.InvariantCulture)}{unit}",
            LocationText = payload.GetOptionalString("site"),
            Latitude = payload.GetOptionalDouble("lat"),
            Longitude = payload.GetOptionalDouble("lng"),
            Priority = priority,
            OccurredAt = payload.GetOptionalDateTimeOffset("timestamp") ?? receivedAt,
            ReceivedAt = receivedAt
        };
    }
}

public sealed class NormalizerResolver
{
    private readonly Dictionary<string, IEventNormalizer> _byType = new(StringComparer.OrdinalIgnoreCase);

    public NormalizerResolver(IEnumerable<IEventNormalizer> normalizers)
    {
        foreach (var normalizer in normalizers)
            foreach (var type in normalizer.SupportedSourceTypes)
                _byType[type] = normalizer;
    }

    public bool Supports(string sourceType) => _byType.ContainsKey(sourceType);

    public IEventNormalizer Resolve(string sourceType) =>
        _byType.TryGetValue(sourceType, out var normalizer)
            ? normalizer
            : throw new InvalidOperationException($"No normalizer registered for source type '{sourceType}'.");
}

/// <summary>Validates the canonical event against the shared contract limits, before it enters the outbox.</summary>
public static class IngestEventValidator
{
    public static void Validate(IngestEventRequest e)
    {
        if (string.IsNullOrWhiteSpace(e.Title)) throw new PayloadValidationException("Title is required.");
        if (e.Title.Length > EventLimits.TitleMaxLength) throw new PayloadValidationException($"Title exceeds {EventLimits.TitleMaxLength} characters.");
        if (e.Description?.Length > EventLimits.DescriptionMaxLength) throw new PayloadValidationException($"Description exceeds {EventLimits.DescriptionMaxLength} characters.");
        if (e.LocationText?.Length > EventLimits.LocationMaxLength) throw new PayloadValidationException($"Location exceeds {EventLimits.LocationMaxLength} characters.");
        if (e.ExternalId?.Length > EventLimits.ExternalIdMaxLength) throw new PayloadValidationException($"External id exceeds {EventLimits.ExternalIdMaxLength} characters.");
        if (e.Latitude is < -90 or > 90) throw new PayloadValidationException("Latitude must be between -90 and 90.");
        if (e.Longitude is < -180 or > 180) throw new PayloadValidationException("Longitude must be between -180 and 180.");
    }
}

internal static class JsonElementExtensions
{
    public static void EnsureObject(this JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
            throw new PayloadValidationException("Payload must be a JSON object.");
    }

    public static string? GetOptionalString(this JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()
            : null;

    public static double? GetOptionalDouble(this JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String when double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
            JsonValueKind.Null => null,
            _ => throw new PayloadValidationException($"'{name}' must be a number.")
        };
    }

    public static DateTimeOffset? GetOptionalDateTimeOffset(this JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        return v.ValueKind == JsonValueKind.String && v.TryGetDateTimeOffset(out var value)
            ? value
            : throw new PayloadValidationException($"'{name}' must be an ISO-8601 date-time.");
    }
}
