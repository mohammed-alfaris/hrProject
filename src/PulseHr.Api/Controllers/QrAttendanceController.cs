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
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    public record IssueRequest(Guid BranchId, Guid? BoundUserId);
    public record ScanRequest(string QrPayload, double Lat, double Lng, string? DeviceId);

    private const int TokenLifetimeSeconds = 60;
    private const string PayloadVersion = "PHRQR1";

    private static int MinutesBetween(TimeOnly later, TimeOnly earlier) =>
        (later.Hour * 60 + later.Minute) - (earlier.Hour * 60 + earlier.Minute);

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
    /// Mobile scans the kiosk QR with their camera. Validates token + geofence then
    /// runs the same check-in (open new segment) or check-out (close latest open) logic
    /// as AttendanceController, including smart مغادرة reconciliation.
    /// </summary>
    [HttpPost("scan")]
    public async Task<IActionResult> Scan([FromBody] ScanRequest req)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.AppUsers.FindAsync(userId);
        if (user?.EmployeeId == null) return Forbid();
        var employeeId = user.EmployeeId.Value;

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

        // 3. Validate state (ordering matters for correct error reporting)
        var now = DateTimeOffset.UtcNow;
        if (token.UsedAt != null)
            return Conflict(new { error = "QrAlreadyUsed" });
        if (token.ExpiresAt <= now)
            return StatusCode(StatusCodes.Status410Gone, new { error = "QrExpired" });
        if (token.BoundUserId != null && token.BoundUserId != userId)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "QrNotForYou" });

        // 4. Geofence — check caller's GPS against the token's branch (the kiosk location)
        if (token.Branch == null)
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "BranchMissing" });
        var inGeo = geo.IsWithinRadius(req.Lat, req.Lng,
            (double)token.Branch.Latitude, (double)token.Branch.Longitude,
            token.Branch.RadiusMeters);
        if (!inGeo)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "OutsideGeofence" });

        // 5. Mark token consumed (will SaveChanges below in same transaction as the attendance row)
        token.UsedAt = now;
        token.UsedByUserId = userId;

        // 6. Decide check-in vs check-out based on whether an open segment exists today.
        var employee = await db.Employees
            .Include(e => e.Department)
            .FirstAsync(e => e.Id == employeeId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var openRow = await db.AttendanceRecords
            .Where(a => a.EmployeeId == employeeId && a.Date == today && a.CheckOutAt == null)
            .OrderByDescending(a => a.CheckInAt)
            .FirstOrDefaultAsync();

        var jordanTime = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3));
        var nowTimeOnly = TimeOnly.FromTimeSpan(jordanTime.TimeOfDay);

        string action;
        AttendanceRecord record;
        object? extension = null;

        if (openRow != null)
        {
            // CHECK-OUT path — close the latest open segment.
            openRow.CheckOutAt = now;
            openRow.CheckOutLat = (decimal)req.Lat;
            openRow.CheckOutLng = (decimal)req.Lng;
            if (employee.Department?.WorkEndTime is { } workEnd)
                openRow.CheckOutLateMinutes = MinutesBetween(nowTimeOnly, workEnd);
            record = openRow;
            action = "checkOut";
        }
        else
        {
            // CHECK-IN path — new segment.
            var hasAnyToday = await db.AttendanceRecords
                .AnyAsync(a => a.EmployeeId == employeeId && a.Date == today);
            int? lateMinutes = (!hasAnyToday && employee.Department?.WorkStartTime is { } ws)
                ? MinutesBetween(nowTimeOnly, ws) : null;

            record = new AttendanceRecord
            {
                EmployeeId = employeeId,
                Date = today,
                CheckInAt = now,
                CheckInLat = (decimal)req.Lat,
                CheckInLng = (decimal)req.Lng,
                BranchId = token.BranchId,
                IsWithinGeo = true,   // we just validated against this branch
                MockGpsFlag = false,
                LateMinutes = lateMinutes,
                DeviceId = req.DeviceId,
                SourceEarlyLeaveRequestId = null,
            };
            db.AttendanceRecords.Add(record);

            // Smart مغادرة reconciliation — same as AttendanceController.CheckIn.
            var lastApproved = await db.EarlyLeaveRequests
                .Include(r => r.Employee)
                .Where(r => r.EmployeeId == employeeId
                         && r.Date == today
                         && r.Status == EarlyLeaveStatus.Approved
                         && r.StartTime <= nowTimeOnly)
                .OrderByDescending(r => r.StartTime)
                .FirstOrDefaultAsync();

            if (lastApproved != null)
            {
                var deltaMin = MinutesBetween(nowTimeOnly, lastApproved.EndTime);
                const int tolerance = 2;
                if (deltaMin < -tolerance)
                {
                    await ShrinkApprovedEarlyLeaveAsync(lastApproved, newEndTime: nowTimeOnly);
                }
                else if (deltaMin > tolerance)
                {
                    extension = new
                    {
                        sourceRequestId = lastApproved.Id,
                        extraMinutes = deltaMin,
                        suggestedStartTime = lastApproved.EndTime.ToString("HH:mm"),
                        suggestedEndTime = nowTimeOnly.ToString("HH:mm"),
                        kind = lastApproved.Kind.ToString(),
                    };
                }
            }
            action = "checkIn";
        }

        await db.SaveChangesAsync();

        return Ok(new
        {
            action,
            record = new
            {
                record.Id,
                record.CheckInAt,
                record.CheckOutAt,
                record.IsWithinGeo,
                record.MockGpsFlag,
                record.LateMinutes,
                record.CheckOutLateMinutes,
            },
            extension,
        });
    }

    /// <summary>
    /// Mirrors AttendanceController.ShrinkApprovedEarlyLeaveAsync — kept inline here
    /// so the auto-shrink runs in the same EF transaction as the QR-driven check-in.
    /// </summary>
    private async Task ShrinkApprovedEarlyLeaveAsync(EarlyLeaveRequest req, TimeOnly newEndTime)
    {
        var newMinutes = MinutesBetween(newEndTime, req.StartTime);
        var diff = req.Minutes - newMinutes;
        if (diff <= 0) return;

        req.EndTime = newEndTime;
        req.Minutes = newMinutes;

        if (req.Kind == EarlyLeaveKind.Personal)
        {
            var bal = await db.LeaveBalances.Include(b => b.LeaveType)
                .FirstOrDefaultAsync(b => b.EmployeeId == req.EmployeeId
                                       && b.LeaveType!.Code == "ANNUAL"
                                       && b.Year == req.Date.Year);
            if (bal != null) bal.UsedHours -= diff / 60m;
        }

        var mode = req.Kind == EarlyLeaveKind.Personal ? "leave" : "work";
        var credit = await db.AttendanceCredits
            .Where(c => c.EmployeeId == req.EmployeeId && c.Date == req.Date && c.Mode == mode)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync();
        if (credit != null) credit.Minutes = newMinutes;
    }
}
