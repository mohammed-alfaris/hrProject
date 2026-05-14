namespace PulseHr.Application.Notifications;

/// <summary>
/// Outbound push delivery. Looks up the recipient's registered device tokens
/// (per-platform) and dispatches a notification payload to FCM. The actual
/// transport (FCM, APNs proxy, no-op stub for dev) is decided by DI.
/// </summary>
public interface IPushSender
{
    /// <summary>Send to all device tokens currently registered for a user.
    /// Best-effort: failures are logged, never thrown — push must never block
    /// the originating business action.</summary>
    Task SendToUserAsync(Guid userId, string title, string body, IDictionary<string, string>? data = null, string? imageUrl = null, CancellationToken ct = default);
}
