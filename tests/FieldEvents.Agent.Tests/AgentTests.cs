using System.Text;
using System.Text.Json;
using FieldEvents.Agent.Configuration;
using FieldEvents.Agent.Normalization;
using FieldEvents.Agent.Security;

namespace FieldEvents.Agent.Tests;

public class HmacSourceAuthenticatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly SourceOptions Source = new() { Id = "sensor-north", Type = "Sensor", Secret = "top-secret" };
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("""{"sensorId":"S-17","value":9.4}""");

    private static HmacSourceAuthenticator Sut() => new(new FixedTimeProvider(Now), TimeSpan.FromMinutes(5));

    private static string Sign(string secret, string timestamp, byte[] body) =>
        "sha256=" + Convert.ToHexString(HmacSourceAuthenticator.ComputeSignature(secret, timestamp, body)).ToLowerInvariant();

    [Fact]
    public void Valid_signature_is_accepted()
    {
        var ts = Now.ToUnixTimeSeconds().ToString();
        Assert.True(Sut().Authenticate(Source, ts, Sign(Source.Secret, ts, Body), Body).Succeeded);
    }

    [Fact]
    public void Signature_made_with_another_secret_is_rejected()
    {
        var ts = Now.ToUnixTimeSeconds().ToString();
        Assert.False(Sut().Authenticate(Source, ts, Sign("wrong-secret", ts, Body), Body).Succeeded);
    }

    [Fact]
    public void Modified_body_is_rejected()
    {
        var ts = Now.ToUnixTimeSeconds().ToString();
        var signature = Sign(Source.Secret, ts, Body);
        var tampered = Encoding.UTF8.GetBytes("""{"sensorId":"S-17","value":1.0}""");
        Assert.False(Sut().Authenticate(Source, ts, signature, tampered).Succeeded);
    }

    [Fact]
    public void Old_timestamp_is_rejected_even_with_valid_signature()
    {
        var ts = Now.AddMinutes(-10).ToUnixTimeSeconds().ToString(); // replayed request
        Assert.False(Sut().Authenticate(Source, ts, Sign(Source.Secret, ts, Body), Body).Succeeded);
    }

    [Theory]
    [InlineData(null, "sha256=00")]
    [InlineData("123", null)]
    [InlineData("not-a-number", "sha256=00")]
    public void Missing_or_malformed_headers_are_rejected(string? ts, string? signature)
    {
        Assert.False(Sut().Authenticate(Source, ts, signature, Body).Succeeded);
    }

    [Fact]
    public void Non_hex_signature_is_rejected()
    {
        var ts = Now.ToUnixTimeSeconds().ToString();
        Assert.False(Sut().Authenticate(Source, ts, "sha256=zz-not-hex", Body).Succeeded);
    }
}

public class NormalizerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Sensor_payload_is_mapped_to_canonical_event()
    {
        var source = new SourceOptions { Id = "sensor-north", Type = "Sensor" };
        var id = Guid.NewGuid();

        var e = new SensorEventNormalizer().Normalize(Json("""
            { "alarmId": "A-991", "sensorId": "S-17", "measurement": "Pressure", "value": 9.4, "threshold": 7.5,
              "unit": "bar", "site": "Pump station 3", "lat": 32.08, "lng": 34.78, "timestamp": "2026-11-26T08:00:00Z" }
            """), source, id, Now);

        Assert.Equal(id, e.EventId);
        Assert.Equal("sensor-north", e.SourceId);
        Assert.Equal("A-991", e.ExternalId);
        Assert.Equal("Pressure alarm - sensor S-17", e.Title);
        Assert.Equal("Critical", e.Priority); // 9.4 >= 7.5 * 1.2
        Assert.Equal("Pump station 3", e.LocationText);
        Assert.Equal(new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero), e.OccurredAt);
    }

    [Fact]
    public void Sensor_payload_without_value_is_rejected()
    {
        var source = new SourceOptions { Id = "s", Type = "Sensor" };
        Assert.Throws<PayloadValidationException>(() =>
            new SensorEventNormalizer().Normalize(Json("""{ "sensorId": "S-17" }"""), source, Guid.NewGuid(), Now));
    }

    [Fact]
    public void Generic_payload_requires_title_and_defaults_occurred_at()
    {
        var source = new SourceOptions { Id = "manual-portal", Type = "Manual" };
        var normalizer = new GenericEventNormalizer();

        Assert.Throws<PayloadValidationException>(() =>
            normalizer.Normalize(Json("""{ "description": "no title" }"""), source, Guid.NewGuid(), Now));

        var e = normalizer.Normalize(Json("""{ "title": "Water leak", "priority": "Low" }"""), source, Guid.NewGuid(), Now);
        Assert.Equal("Water leak", e.Title);
        Assert.Equal(Now, e.OccurredAt);
    }

    [Fact]
    public void Resolver_picks_normalizer_by_source_type_case_insensitive()
    {
        var resolver = new NormalizerResolver([new GenericEventNormalizer(), new SensorEventNormalizer()]);
        Assert.IsType<SensorEventNormalizer>(resolver.Resolve("sensor"));
        Assert.IsType<GenericEventNormalizer>(resolver.Resolve("ExternalSystem"));
        Assert.False(resolver.Supports("Unknown"));
    }

    [Fact]
    public void Validator_rejects_oversized_title()
    {
        var e = new GenericEventNormalizer().Normalize(
            Json($$"""{ "title": "{{new string('x', 201)}}" }"""),
            new SourceOptions { Id = "m", Type = "Manual" }, Guid.NewGuid(), Now);
        Assert.Throws<PayloadValidationException>(() => IngestEventValidator.Validate(e));
    }
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
