using PulseHr.Domain.Entities;

namespace PulseHr.Application.Notifications;

public class NotificationPayload
{
    public Guid? UserId { get; set; }
    public string? Role { get; set; }
    public NotificationKind Kind { get; set; }
    public string TitleAr { get; set; } = string.Empty;
    public string TitleEn { get; set; } = string.Empty;
    public string? BodyAr { get; set; }
    public string? BodyEn { get; set; }
    public string? Url { get; set; }
    public string? ImageUrl { get; set; }      // optional banner image shown by FCM
    public string? EmailTo { get; set; }       // optional out-of-band email recipient
}

public interface INotificationService
{
    /// <summary>
    /// Persists an in-app Notification row and (if EmailTo is set) hands the payload to the
    /// configured <see cref="IEmailSender"/>. Failures don't throw — notification dispatch
    /// must never block a business workflow.
    /// </summary>
    Task NotifyAsync(NotificationPayload payload, CancellationToken ct = default);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}
