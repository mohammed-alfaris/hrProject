using Microsoft.Extensions.Logging;
using PulseHr.Application.Notifications;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Infrastructure.Notifications;

public class NotificationService(PulseHrDbContext db, IEmailSender email, ILogger<NotificationService> logger)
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
