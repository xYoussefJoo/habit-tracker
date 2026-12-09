using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using HabitTracker.Application;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Configuration;
using DomainSubscription = HabitTracker.Domain.PushSubscription;
using WireSubscription = Lib.Net.Http.WebPush.PushSubscription;

namespace HabitTracker.Infrastructure;

/// <summary>
/// Web Push with VAPID (Lib.Net.Http.WebPush). Keys come from configuration:
/// Push:PublicKey, Push:PrivateKey, Push:Subject ("mailto:you@example.com"). See docs/NOTIFICATIONS.md.
/// </summary>
public sealed class WebPushSender : IPushSender
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly PushServiceClient? _client;

    public WebPushSender(HttpClient http, IConfiguration config)
    {
        var publicKey = config["Push:PublicKey"];
        var privateKey = config["Push:PrivateKey"];
        if (string.IsNullOrWhiteSpace(publicKey) || string.IsNullOrWhiteSpace(privateKey)) return;

        VapidPublicKey = publicKey;
        _client = new PushServiceClient(http)
        {
            DefaultAuthentication = new VapidAuthentication(publicKey, privateKey)
            {
                Subject = config["Push:Subject"] ?? "mailto:admin@example.com",
            },
            DefaultTimeToLive = (int)TimeSpan.FromHours(12).TotalSeconds,
        };
    }

    public string? VapidPublicKey { get; }

    public async Task<PushResult> SendAsync(DomainSubscription subscription, PushPayload payload, CancellationToken ct)
    {
        if (_client is null) return new PushResult(PushOutcome.Failed, "Push is not configured (Push:PublicKey / Push:PrivateKey).");

        var wire = new WireSubscription { Endpoint = subscription.Endpoint };
        wire.SetKey(PushEncryptionKeyName.P256DH, subscription.P256dh);
        wire.SetKey(PushEncryptionKeyName.Auth, subscription.Auth);

        try
        {
            await _client.RequestPushMessageDeliveryAsync(wire, new PushMessage(JsonSerializer.Serialize(payload, Json)), ct);
            return new PushResult(PushOutcome.Ok);
        }
        catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return new PushResult(PushOutcome.Gone, ex.Message);
        }
        catch (Exception ex) when (ex is PushServiceClientException or HttpRequestException or TaskCanceledException)
        {
            return new PushResult(PushOutcome.Failed, ex.Message);
        }
    }

    /// <summary>New VAPID key pair (P-256): public = uncompressed point, private = scalar, both base64url.</summary>
    public static (string PublicKey, string PrivateKey) GenerateVapidKeys()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdsa.ExportParameters(includePrivateParameters: true);
        var publicKey = new byte[65];
        publicKey[0] = 0x04;
        p.Q.X!.CopyTo(publicKey, 1);
        p.Q.Y!.CopyTo(publicKey, 33);
        return (Base64Url(publicKey), Base64Url(p.D!));
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
