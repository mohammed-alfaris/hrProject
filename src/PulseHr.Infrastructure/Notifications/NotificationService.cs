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
            // must not roll back the DB insert above. Title/body default to
            // the English copy — the mobile picks locale based on its own state
            // when it renders from the data payload. Role-targeted notifications
            // (no specific UserId) skip push for now.
            if (payload.UserId is { } uid && uid != Guid.Empty)
            {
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
                await push.SendToUserAsync(uid, payload.TitleEn, payload.BodyEn ?? "", data, payload.ImageUrl, ct);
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
