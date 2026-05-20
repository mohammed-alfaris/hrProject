using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PulseHr.Application.Notifications;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Infrastructure.Notifications;

/// <summary>
/// Firebase Cloud Messaging implementation of IPushSender.
///
/// FirebaseApp is a process-wide singleton — we initialize lazily on first use
/// from the service-account JSON pointed at by <c>GOOGLE_APPLICATION_CREDENTIALS</c>
/// (Docker-mounted at /run/secrets/firebase.json in prod). If the env isn't set
/// or the file is missing, the sender becomes a no-op so the rest of the app
/// keeps working — push is a non-essential delivery channel.
///
/// Invalid / expired tokens returned by FCM (Unregistered / InvalidArgument)
/// are pruned from <c>device_push_tokens</c> so we don't keep re-trying them.
/// </summary>
public class FcmPushSender : IPushSender
{
    private readonly PulseHrDbContext _db;
    private readonly ILogger<FcmPushSender> _log;
    private static readonly object _initLock = new();
    private static bool _initAttempted;
    private static bool _ready;

    public FcmPushSender(PulseHrDbContext db, ILogger<FcmPushSender> log, IConfiguration config)
    {
        _db = db;
        _log = log;
        EnsureInit(config);
    }

    private void EnsureInit(IConfiguration config)
    {
        if (_initAttempted) return;
        lock (_initLock)
        {
            if (_initAttempted) return;
            _initAttempted = true;
            try
            {
                if (FirebaseApp.DefaultInstance != null)
                {
                    _ready = true;
                    return;
                }
                var path = Environment.GetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS")
                           ?? config["Firebase:CredentialsPath"];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    _log.LogWarning("FCM disabled: GOOGLE_APPLICATION_CREDENTIALS not set or file not found ({Path}).", path);
                    return;
                }
                FirebaseApp.Create(new AppOptions { Credential = GoogleCredential.FromFile(path) });
                _ready = true;
                _log.LogInformation("FCM initialized from {Path}.", path);
            }
            catch (Exception e)
            {
                _log.LogError(e, "FCM init failed — push delivery disabled.");
            }
        }
    }

    public async Task SendToUserAsync(Guid userId, string title, string body, IDictionary<string, string>? data = null, string? imageUrl = null, CancellationToken ct = default)
    {
        if (!_ready) return;

        // Union of the device_push_tokens entries + AppUser.FcmToken mirror.
        // Either source alone is enough — the mirror covers the case where the
        // mobile only managed to write the AppUser column (e.g. earlier iOS
        // builds where the multi-device insert failed but the column update
        // succeeded).
        var multiDevice = await _db.DevicePushTokens
            .Where(t => t.UserId == userId)
            .Select(t => t.Token)
            .ToListAsync(ct);
        var userMirror = await _db.AppUsers
            .Where(u => u.Id == userId)
            .Select(u => u.FcmToken)
            .FirstOrDefaultAsync(ct);
        var set = new HashSet<string>(multiDevice, StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(userMirror)) set.Add(userMirror!);
        var tokens = set.ToList();
        if (tokens.Count == 0) return;

        // FCM's SendEachForMulticast caps at 500 tokens — fine for our 1-user use-case.
        var message = new MulticastMessage
        {
            Tokens = tokens,
            Notification = new Notification
            {
                Title = title,
                Body = body,
                ImageUrl = imageUrl,
            },
            Data = data?.ToDictionary(kv => kv.Key, kv => kv.Value),
            Android = new AndroidConfig
            {
                Priority = Priority.High,
                Notification = imageUrl is null ? null : new AndroidNotification { ImageUrl = imageUrl },
            },
            Apns = new ApnsConfig
            {
                // Apple-required headers for iOS 13+. Without apns-push-type, Apple may
                // throttle or drop the push silently. Visible alerts use priority 10.
                Headers = new Dictionary<string, string>
                {
                    ["apns-push-type"] = "alert",
                    ["apns-priority"] = "10",
                },
                Aps = new Aps
                {
                    Sound = "default",
                    Badge = 1,
                    // ContentAvailable is intentionally NOT set here. Setting it true on
                    // every visible alert makes iOS treat the push as a "double-purpose"
                    // (alert + silent wake) which the OS aggressively throttles. Use a
                    // dedicated silent-push code path if/when we need background wake.
                    MutableContent = imageUrl is not null,  // required for iOS notification-service-extension to render the image
                },
                FcmOptions = imageUrl is null ? null : new ApnsFcmOptions { ImageUrl = imageUrl },
            },
        };

        try
        {
            var resp = await SendWithRetryAsync(message, ct);
            if (resp.FailureCount == 0) return;

            // Prune dead tokens so we stop trying.
            var dead = new List<string>();
            for (var i = 0; i < resp.Responses.Count; i++)
            {
                var r = resp.Responses[i];
                if (r.IsSuccess) continue;
                var ec = r.Exception?.MessagingErrorCode;
                if (ec is MessagingErrorCode.Unregistered
                    or MessagingErrorCode.InvalidArgument
                    or MessagingErrorCode.SenderIdMismatch)
                {
                    dead.Add(tokens[i]);
                }
                else
                {
                    _log.LogWarning(r.Exception, "FCM send failed for token {TokenSuffix}: {Code}", Tail(tokens[i]), ec);
                }
            }
            if (dead.Count > 0)
            {
                var rows = await _db.DevicePushTokens.Where(t => dead.Contains(t.Token)).ToListAsync(ct);
                _db.DevicePushTokens.RemoveRange(rows);
                // Clear any AppUser mirror pointing at a now-dead token.
                var mirroredUsers = await _db.AppUsers
                    .Where(u => u.FcmToken != null && dead.Contains(u.FcmToken!))
                    .ToListAsync(ct);
                foreach (var u in mirroredUsers)
                {
                    u.FcmToken = null;
                    u.FcmPlatform = null;
                    u.FcmTokenUpdatedAt = null;
                }
                await _db.SaveChangesAsync(ct);
                _log.LogInformation("Pruned {Count} dead FCM tokens.", rows.Count);
            }
        }
        catch (Exception e)
        {
            _log.LogError(e, "FCM dispatch failed for user {UserId}.", userId);
        }
    }

    // Retries the multicast send on transient FCM errors (Unavailable/Internal/network).
    // Per-token errors like Unregistered are returned in the response and handled by the
    // caller — they should not trigger a retry.
    private async Task<BatchResponse> SendWithRetryAsync(MulticastMessage message, CancellationToken ct)
    {
        var delays = new[] { 200, 600, 1500 };
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await FirebaseMessaging.DefaultInstance.SendEachForMulticastAsync(message, ct);
            }
            catch (FirebaseMessagingException ex) when (attempt < delays.Length &&
                (ex.MessagingErrorCode is MessagingErrorCode.Unavailable
                    or MessagingErrorCode.Internal))
            {
                _log.LogWarning(ex, "FCM transient failure ({Code}); retry {Attempt} in {Delay}ms", ex.MessagingErrorCode, attempt + 1, delays[attempt]);
                await Task.Delay(delays[attempt], ct);
            }
            catch (HttpRequestException ex) when (attempt < delays.Length)
            {
                _log.LogWarning(ex, "FCM network failure; retry {Attempt} in {Delay}ms", attempt + 1, delays[attempt]);
                await Task.Delay(delays[attempt], ct);
            }
        }
    }

    // Tokens are routable identifiers — log only the last 8 chars so they remain
    // useful for correlating with FCM dashboard reports without leaking the full ID.
    private static string Tail(string token)
        => string.IsNullOrEmpty(token) ? "(empty)" :
           token.Length <= 8 ? token : "…" + token[^8..];
}

/// <summary>No-op fallback when push is intentionally disabled (dev, tests).</summary>
public class ConsolePushSender : IPushSender
{
    private readonly ILogger<ConsolePushSender> _log;
    public ConsolePushSender(ILogger<ConsolePushSender> log) => _log = log;

    public Task SendToUserAsync(Guid userId, string title, string body, IDictionary<string, string>? data = null, string? imageUrl = null, CancellationToken ct = default)
    {
        _log.LogInformation("[push-stub] {UserId} → {Title}: {Body}", userId, title, body);
        return Task.CompletedTask;
    }
}
