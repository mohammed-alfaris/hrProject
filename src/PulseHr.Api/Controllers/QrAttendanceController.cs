using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Localization;
using PulseHr.Api.Middleware;
using PulseHr.Api.Resources;
using PulseHr.Application.Attendance.Services;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// QR-code attendance kiosk endpoints. The kiosk page (/kiosk on the admin web) calls
/// /qr/issue every 5s to get a fresh rotating token. The mobile app calls /qr/scan with
/// the scanned payload + GPS — server validates token freshness + uniqueness +
/// geofence, then runs the same multi-segment check-in/out + reconciliation logic as
/// AttendanceController.
/// </summary>
[ApiController]
[Route("api/v1/attendance/qr")]
[Authorize]
public class QrAttendanceController(
    PulseHrDbContext db,
    GeofenceService geo,
    PulseHr.Api.Services.AttendanceClassifierService classifier,
    IStringLocalizer<SharedResources> loc,
    PulseHr.Application.Notifications.INotificationService notify) : ControllerBase
{
    public record IssueRequest(Guid BranchId, Guid? BoundUserId);
    public record ScanRequest(string QrPayload, double Lat, double Lng, string? DeviceId);

    private const int TokenLifetimeSeconds = 60;
    private const string PayloadVersion = "PHRQR1";

    private static string NewTokenString()
    {
        // 9 bytes → 12 Base64-URL chars after padding strip
        Span<byte> bytes = stackalloc byte[9];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    /// <summary>
    /// Public kiosk-friendly listing of branches. Returns just enough for the dropdown
    /// (id + names). Marked AllowAnonymous so the kiosk page can render without an
    /// HR account being logged in on the entrance display.
    /// </summary>
    [HttpGet("branches")]
    [AllowAnonymous]
    public async Task<IActionResult> Branches()
    {
        var branches = await db.Branches
            .Where(b => b.IsActive)
            .OrderBy(b => b.NameEn)
            .Select(b => new { b.Id, b.NameEn, b.NameAr })
            .ToListAsync();
        return Ok(branches);
    }

    /// <summary>
    /// Kiosk poll: idempotent. If the branch already has an active unconsumed token
    /// with the same binding, returns it unchanged so the kiosk QR stays visually
    /// stable for the full lifetime (TokenLifetimeSeconds). Only when no live token
    /// exists — because it expired naturally OR a scan consumed it OR the binding
    /// changed — do we rotate out anything stale and issue a fresh one. Net effect:
    /// the kiosk can poll every few seconds for snappy post-scan refresh, but the
    /// QR only changes ~once per minute (or right after a scan).
    ///
    /// AllowAnonymous so the kiosk display can run unattended at the entrance — the
    /// scan endpoint still requires an authenticated employee + valid geofence, so
    /// the worst a stranger calling Issue can do is mint short-lived single-use
    /// tokens that expire in 60s.
    /// </summary>
    [HttpPost("issue")]
    [AllowAnonymous]
    public async Task<IActionResult> Issue([FromBody] IssueRequest req)
    {
        var branch = await db.Branches.FindAsync(req.BranchId);
        if (branch == null) return NotFound(new { error = "BranchNotFound" });

        var now = DateTimeOffset.UtcNow;

        // Reuse the live token if one exists with the requested binding.
        var existing = await db.QrAttendanceTokens
            .Where(t => t.BranchId == req.BranchId
                     && t.UsedAt == null
                     && t.ExpiresAt > now
                     && t.BoundUserId == req.BoundUserId)
            .OrderByDescending(t => t.IssuedAt)
            .FirstOrDefaultAsync();

        if (existing != null)
        {
            var keepPayload = $"{PayloadVersion}|{existing.Token}|{existing.IssuedAt.ToUnixTimeMilliseconds()}|{(existing.BoundUserId?.ToString() ?? "")}";
            return Ok(new
            {
                token = existing.Token,
                issuedAt = existing.IssuedAt,
                expiresAt = existing.ExpiresAt,
                qrPayload = keepPayload,
            });
        }

        // Rotate out: no usable token for this binding, but there could still be other
        // active tokens (e.g. a generic kiosk token when the kiosk now wants a bound one).
        // Invalidate them so we always have at most one live token per branch.
        var stale = await db.QrAttendanceTokens
            .Where(t => t.BranchId == req.BranchId && t.UsedAt == null && t.ExpiresAt > now)
            .ToListAsync();
        foreach (var s in stale) s.ExpiresAt = now;

        var fresh = new QrAttendanceToken
        {
            Token = NewTokenString(),
            IssuedAt = now,
            ExpiresAt = now.AddSeconds(TokenLifetimeSeconds),
            BranchId = req.BranchId,
            BoundUserId = req.BoundUserId,
        };
        db.QrAttendanceTokens.Add(fresh);
        await db.SaveChangesAsync();

        var qrPayload = $"{PayloadVersion}|{fresh.Token}|{fresh.IssuedAt.ToUnixTimeMilliseconds()}|{(fresh.BoundUserId?.ToString() ?? "")}";

        return Ok(new
        {
            token = fresh.Token,
            issuedAt = fresh.IssuedAt,
            expiresAt = fresh.ExpiresAt,
            qrPayload,
        });
    }

    /// <summary>
    /// Phase 15: validates token + delegates to the AttendanceClassifierService.
    /// The classifier owns the new single-envelope model — every scan resolves to one of
    /// CheckIn / CheckInAndLeaveReturn / LeaveOut / LeaveReturn / CheckOutAndLeaveOut /
    /// CheckOut, plus rejections for already-closed-day or on-full-day-leave states.
    /// </summary>
    [HttpPost("scan")]
    public async Task<IActionResult> Scan([FromBody] ScanRequest req)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.AppUsers.FindAsync(userId);
        if (user?.EmployeeId == null) return Forbid();

        // 1. Parse payload
        var parts = (req.QrPayload ?? "").Split('|');
        if (parts.Length < 2 || parts[0] != PayloadVersion || string.IsNullOrWhiteSpace(parts[1]))
            return BadRequest(new { error = "InvalidQrFormat" });
        var tokenStr = parts[1];

        // 2. Look up token
        var token = await db.QrAttendanceTokens
            .Include(t => t.Branch)
            .FirstOrDefaultAsync(t => t.Token == tokenStr);
        if (token == null) return NotFound(new { error = "QrNotFound" });

        // 3. Validate token state (ordering matters for correct error reporting)
        var now = DateTimeOffset.UtcNow;
        if (token.UsedAt != null)
            return Conflict(new { error = "QrAlreadyUsed" });
        if (token.ExpiresAt <= now)
            return StatusCode(StatusCodes.Status410Gone, new { error = "QrExpired" });
        if (token.BoundUserId != null && token.BoundUserId != userId)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "QrNotForYou" });
        if (token.Branch == null)
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "BranchMissing" });

        // 4. Classify + apply (geofence checked inside classifier against the kiosk's branch)
        var result = await classifier.ClassifyAndApplyAsync(
            user.EmployeeId.Value, req.Lat, req.Lng, token.Branch, req.DeviceId, ipAddress: null, now);

        if (result.Error is not null)
        {
            // Token NOT consumed on rejection — let the user retry after fixing the situation.
            return result.Error switch
            {
                "OutsideGeofence" => StatusCode(StatusCodes.Status403Forbidden, new { error = "OutsideGeofence" }),
                "OnFullDayLeave"  => StatusCode(StatusCodes.Status409Conflict, new { error = "OnFullDayLeave" }),
                "AlreadyCheckedOut" => StatusCode(StatusCodes.Status409Conflict, new { error = "AlreadyCheckedOut" }),
                "TooEarlyToCheckOut" => StatusCode(StatusCodes.Status409Conflict, new { error = "TooEarlyToCheckOut" }),
                "NoSchedule" => BadRequest(new { error = "NoSchedule" }),
                _ => BadRequest(new { error = result.Error }),
            };
        }

        // 5. Token consumed only on success
        token.UsedAt = now;
        token.UsedByUserId = userId;
        await db.SaveChangesAsync();

        // 6. Self-notification for attendance audit trail. CheckIn / CheckOut
        // get their own kind so the mobile inbox can sort. Mid-day leave scans
        // are covered by the مغادرة approval/rejection notifications instead.
        await EmitAttendanceNotificationAsync(userId, result);

        return Ok(new
        {
            action = OutcomeToActionString(result.Outcome),
            record = result.Record == null ? null : new
            {
                result.Record.Id,
                result.Record.CheckInAt,
                result.Record.CheckOutAt,
                result.Record.IsWithinGeo,
                result.Record.IsCheckOutWithinGeo,
                result.Record.MockGpsFlag,
            },
            leave = result.Leave == null ? null : new
            {
                result.Leave.Id,
                StartTime = result.Leave.StartTime.ToString("HH:mm"),
                EndTime = result.Leave.EndTime.ToString("HH:mm"),
                result.Leave.ActualOutAt,
                result.Leave.ActualInAt,
                result.Leave.ActualOutInRange,
                result.Leave.ActualInInRange,
            },
            extension = result.Extension,
            shrinkApplied = result.ShrinkApplied,
            annualLeaveCancelled = result.AnnualLeaveCancelled,
        });
    }

    private static string OutcomeToActionString(PulseHr.Api.Services.AttendanceClassifierService.Outcome o) => o switch
    {
        PulseHr.Api.Services.AttendanceClassifierService.Outcome.CheckIn => "checkIn",
        PulseHr.Api.Services.AttendanceClassifierService.Outcome.CheckInAndLeaveReturn => "checkInAndLeaveReturn",
        PulseHr.Api.Services.AttendanceClassifierService.Outcome.LeaveOut => "leaveOut",
        PulseHr.Api.Services.AttendanceClassifierService.Outcome.LeaveReturn => "leaveReturn",
        PulseHr.Api.Services.AttendanceClassifierService.Outcome.CheckOutAndLeaveOut => "checkOutAndLeaveOut",
        PulseHr.Api.Services.AttendanceClassifierService.Outcome.CheckOut => "checkOut",
        _ => "unknown",
    };

    private async Task EmitAttendanceNotificationAsync(Guid userId, PulseHr.Api.Services.AttendanceClassifierService.ScanResult result)
    {
        var outcome = result.Outcome;
        var isCheckIn = outcome == PulseHr.Api.Services.AttendanceClassifierService.Outcome.CheckIn
                     || outcome == PulseHr.Api.Services.AttendanceClassifierService.Outcome.CheckInAndLeaveReturn;
        var isCheckOut = outcome == PulseHr.Api.Services.AttendanceClassifierService.Outcome.CheckOut
                      || outcome == PulseHr.Api.Services.AttendanceClassifierService.Outcome.CheckOutAndLeaveOut;

        if (isCheckIn || isCheckOut)
        {
            var iso = isCheckIn ? result.Record?.CheckInAt : result.Record?.CheckOutAt;
            var hhmm = iso?.ToOffset(TimeSpan.FromHours(3)).ToString("HH:mm") ?? "";
            await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
            {
                UserId = userId,
                Kind = isCheckIn
                    ? PulseHr.Domain.Entities.NotificationKind.CheckedIn
                    : PulseHr.Domain.Entities.NotificationKind.CheckedOut,
                TitleAr = isCheckIn ? "تم تسجيل الحضور" : "تم تسجيل الانصراف",
                TitleEn = isCheckIn ? "Checked in" : "Checked out",
                BodyAr = isCheckIn ? $"تم تسجيل حضورك الساعة {hhmm}" : $"تم تسجيل انصرافك الساعة {hhmm}",
                BodyEn = isCheckIn ? $"Checked in at {hhmm}" : $"Checked out at {hhmm}",
                Url = "/attendance",
            });
        }

        // Phase 17: auto-cancel of today's annual leave fires a separate notification
        // so it lands in the inbox even if the user dismissed the mobile dialog.
        if (result.AnnualLeaveCancelled is not null)
        {
            await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
            {
                UserId = userId,
                Kind = PulseHr.Domain.Entities.NotificationKind.LeaveAutoCancelled,
                TitleAr = "تم إلغاء الإجازة",
                TitleEn = "Annual leave cancelled",
                BodyAr = "تم إلغاء المتبقي من إجازتك بعد تسجيل الحضور. أنشئ طلباً جديداً إذا احتجت.",
                BodyEn = "Your remaining annual leave was cancelled on check-in. File a new request if needed.",
                Url = "/leaves",
            });
        }
    }
}
