using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebPush;

namespace FieldEvents.Infrastructure.Push;

/// <summary>
/// Provides the VAPID key pair that identifies this server to browser push services.
/// Production: keys come from configuration / a secret store.
/// Development: generated on first run and persisted to a local file, so existing browser subscriptions
/// stay valid across restarts (a new key pair would invalidate all of them).
/// </summary>
public sealed class VapidKeyProvider
{
    public string PublicKey { get; }
    public string PrivateKey { get; }

    public VapidKeyProvider(IOptions<PushOptions> options, IHostEnvironment env, ILogger<VapidKeyProvider> logger)
    {
        var o = options.Value;
        if (!string.IsNullOrWhiteSpace(o.PublicKey) && !string.IsNullOrWhiteSpace(o.PrivateKey))
        {
            PublicKey = o.PublicKey;
            PrivateKey = o.PrivateKey;
            return;
        }

        var path = Path.IsPathRooted(o.KeysFile) ? o.KeysFile : Path.Combine(env.ContentRootPath, o.KeysFile);
        if (File.Exists(path))
        {
            var stored = JsonSerializer.Deserialize<StoredKeys>(File.ReadAllText(path))
                         ?? throw new InvalidOperationException($"Invalid VAPID keys file: {path}");
            PublicKey = stored.PublicKey;
            PrivateKey = stored.PrivateKey;
            return;
        }

        var generated = VapidHelper.GenerateVapidKeys();
        PublicKey = generated.PublicKey;
        PrivateKey = generated.PrivateKey;
        File.WriteAllText(path, JsonSerializer.Serialize(new StoredKeys(PublicKey, PrivateKey)));
        logger.LogWarning("Generated new VAPID keys at {Path} (development only - use a secret store in production)", path);
    }

    private sealed record StoredKeys(string PublicKey, string PrivateKey);
}
