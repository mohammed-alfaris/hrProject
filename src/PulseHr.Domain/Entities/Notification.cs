namespace PulseHr.Domain.Entities;

public enum NotificationKind
{
    LeaveRequested,
    LeaveApproved,
    LeaveRejected,
    LeaveAutoCancelled,        // Phase 17 — check-in cancels today's annual leave
    PayrollPosted,
    EarlyLeaveRequested,
    EarlyLeaveApproved,
    EarlyLeaveRejected,
    EarlyLeaveMarkedTaken,     // admin marks an unused مغادرة as taken
    CheckedIn,                 // employee scanned/punched in
    CheckedOut,                // employee scanned/punched out
    ManualCheckInApproved,
    ManualCheckInRejected,
    ContractExpiring,
    ProbationEnding,
    DocumentExpiring,
    Other,
}

/// <summary>
/// Mobile push token registered by the Flutter client. Used by a future FCM/APNs sender
/// to deliver leave-approval / payroll-posted notifications to the employee's phone.
/// </summary>
public class DevicePushToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Token { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;     // "ios" / "android" / "web"
    public string? DeviceModel { get; set; }
    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastSeenAt { get; set; }
    public AppUser? User { get; set; }
}

/// <summary>
/// Single in-app notification. Targets either a specific user (UserId) or a role broadcast (Role).
/// Marked read when the recipient acknowledges; otherwise surfaces in the bell-icon dropdown.
/// </summary>
public class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string? Role { get; set; }     // Broadcast to a role (e.g. all HRAdmin) when UserId is null
    public NotificationKind Kind { get; set; }
    public string TitleAr { get; set; } = string.Empty;
    public string TitleEn { get; set; } = string.Empty;
    public string? BodyAr { get; set; }
    public string? BodyEn { get; set; }
    public string? Url { get; set; }       // Optional click-through link in the admin web
    public bool IsRead { get; set; } = false;
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public AppUser? User { get; set; }
}
