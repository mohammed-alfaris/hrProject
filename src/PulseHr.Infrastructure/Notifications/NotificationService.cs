using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PulseHr.Application.Notifications;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Infrastructure.Notifications;

public class NotificationService(
    PulseHrDbContext db,
    IEmailSender email,
    IPushSender push,
    ILogger<NotificationService> logger)
    : INotificationService
{
    public async Task NotifyAsync(NotificationPayload payload, CancellationToken ct = default)
    {
        try
        {
            db.Notifications.Add(new Notification
            {
                UserId = payload.UserId,
                Role = payload.Role,
                Kind = payload.Kind,
                TitleAr = payload.TitleAr,
                TitleEn = payload.TitleEn,
                BodyAr = payload.BodyAr,
                BodyEn = payload.BodyEn,
                Url = payload.Url,
            });
            await db.SaveChangesAsync(ct);

            if (!string.IsNullOrEmpty(payload.EmailTo))
                await email.SendAsync(payload.EmailTo, payload.TitleEn, payload.BodyEn ?? "", ct);

            // Push to the user's registered devices. Best-effort: push failures
            // must not roll back the DB insert above. The OS-level banner uses
            // the recipient's stored Locale (set by the mobile on login + toggle);
            // falls back to English when not set. The data payload always carries
            // both languages so the in-app inbox can render whichever locale is
            // active at view time. Role-targeted notifications skip push.
            if (payload.UserId is { } uid && uid != Guid.Empty)
            {
                var locale = await db.AppUsers
                    .Where(u => u.Id == uid)
                    .Select(u => u.Locale)
                    .FirstOrDefaultAsync(ct);
                var useAr = string.Equals(locale, "ar", StringComparison.OrdinalIgnoreCase);
                var pushTitle = useAr ? payload.TitleAr : payload.TitleEn;
                var pushBody = useAr ? (payload.BodyAr ?? "") : (payload.BodyEn ?? "");
                // Fallback if the picked language was empty (e.g. body only set on one side).
                if (string.IsNullOrWhiteSpace(pushTitle)) pushTitle = useAr ? payload.TitleEn : payload.TitleAr;
                if (string.IsNullOrWhiteSpace(pushBody)) pushBody = useAr ? (payload.BodyEn ?? "") : (payload.BodyAr ?? "");

                var data = new Dictionary<string, string>
                {
                    ["kind"] = payload.Kind.ToString(),
                    ["titleAr"] = payload.TitleAr,
                    ["titleEn"] = payload.TitleEn,
                    ["bodyAr"] = payload.BodyAr ?? "",
                    ["bodyEn"] = payload.BodyEn ?? "",
                    ["url"] = payload.Url ?? "",
                    ["imageUrl"] = payload.ImageUrl ?? "",
                };
                await push.SendToUserAsync(uid, pushTitle, pushBody, data, payload.ImageUrl, ct);
            }
        }
        catch (Exception ex)
        {
            // Never block the business workflow on notification failure.
            logger.LogWarning(ex, "Notification dispatch failed for kind {Kind}", payload.Kind);
        }
    }
}

/// <summary>
/// Dev-only email sender — writes to the application logger instead of sending real mail.
/// Production should bind a SmtpSender / SendGridSender / SES sender.
/// </summary>
public class ConsoleEmailSender(ILogger<ConsoleEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        logger.LogInformation("📨 [DEV EMAIL] to={To} subject={Subject}\n{Body}", to, subject, body);
        return Task.CompletedTask;
    }
}
