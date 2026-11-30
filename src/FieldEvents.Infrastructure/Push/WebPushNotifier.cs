using System.Net;
using System.Text.Json;
using FieldEvents.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebPush;
using WebPushSubscription = WebPush.PushSubscription;

namespace FieldEvents.Infrastructure.Push;

public sealed class PushOptions
{
    public const string SectionName = "Push";

    /// <summary>Contact for the push service operator (VAPID "sub"). mailto: or https: URL.</summary>
    public string Subject { get; set; } = "mailto:admin@fieldevents.local";
    public string? PublicKey { get; set; }
    public string? PrivateKey { get; set; }

    /// <summary>Dev convenience: if no keys are configured they are generated once and stored here.</summary>
    public string KeysFile { get; set; } = "vapid-keys.json";
}

/// <summary>
/// Mode B transport: Web Push (RFC 8030 + VAPID RFC 8292).
/// The browser vendor's push service (FCM / Mozilla / WNS) delivers the message to the device;
/// the service worker shows it even if no tab of the app is open.
/// The payload is encrypted end-to-end with the subscription keys (RFC 8291) - the push service cannot read it.
/// </summary>
internal sealed class WebPushNotifier(
    IPushSubscriptionRepository subscriptions,
    VapidKeyProvider keys,
    IOptions<PushOptions> options,
    ILogger<WebPushNotifier> logger) : IPushNotifier
{
    private static readonly WebPushClient Client = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task SendAsync(IReadOnlyCollection<Guid> userIds, PushMessage message, CancellationToken ct)
    {
        var targets = await subscriptions.ListForUsersAsync(userIds, ct);
        if (targets.Count == 0)
        {
            logger.LogDebug("No push subscriptions for {UserCount} offline user(s)", userIds.Count);
            return;
        }

        var vapid = new VapidDetails(options.Value.Subject, keys.PublicKey, keys.PrivateKey);
        var payload = JsonSerializer.Serialize(message, Json);

        foreach (var target in targets)
        {
            try
            {
                await Client.SendNotificationAsync(new WebPushSubscription(target.Endpoint, target.P256dh, target.Auth), payload, vapid);
            }
            catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                // The browser revoked the subscription (user unsubscribed / cleared data). Clean it up.
                logger.LogInformation("Push subscription {SubscriptionId} expired - removing", target.Id);
                await subscriptions.RemoveAsync(target.Id, ct);
            }
            catch (Exception ex)
            {
                // One failing device must not stop the others.
                logger.LogWarning(ex, "Push to subscription {SubscriptionId} failed", target.Id);
            }
        }
    }
}
