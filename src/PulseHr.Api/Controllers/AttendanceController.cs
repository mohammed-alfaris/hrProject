using System.Security.Claims;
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

[ApiController]
[Route("api/v1/attendance")]
[Authorize]
public class AttendanceController(PulseHrDbContext db, GeofenceService geo,
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    public record CheckInRequest(double Lat, double Lng, string? DeviceId, string? IpAddress);
    public record CheckOutRequest(double Lat, double Lng);

    private static int MinutesBetween(TimeOnly later, TimeOnly earlier) =>
        (later.Hour * 60 + later.Minute) - (earlier.Hour * 60 + earlier.Minute);

    [HttpPost("check-in")]
    public async Task<IActionResult> CheckIn([FromBody] CheckInRequest req)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.AppUsers.FindAsync(userId);
        if (user?.EmployeeId == null) return Forbid();

        var employeeId = user.EmployeeId.Value;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Multi-segment: only block if there's an OPEN row (employee hasn't checked out yet).
        // If their last segment is closed, allow a new segment.
        if (await db.AttendanceRecords.AnyAsync(a =>
                a.EmployeeId == employeeId && a.Date == today && a.CheckOutAt == null))
            return Conflict(new { error = loc["AlreadyCheckedIn"].Value });

        // First segment of the day → compute lateness vs WorkStartTime.
        // Subsequent segments are mid-day re-checkins; lateness is irrelevant for them.
        var hasAnyToday = await db.AttendanceRecords
            .AnyAsync(a => a.EmployeeId == employeeId && a.Date == today);

        var employee = await db.Employees
            .Include(e => e.Branch)
            .Include(e => e.Department)
            .FirstAsync(e => e.Id == employeeId);
        bool isWithinGeo = false;
        bool mockGps = false;

        if (employee.Branch != null)
        {
            isWithinGeo = geo.IsWithinRadius(req.Lat, req.Lng,
                (double)employee.Branch.Latitude, (double)employee.Branch.Longitude,
                employee.Branch.RadiusMeters);

            var lastRecord = await db.AttendanceRecords
                .Where(a => a.EmployeeId == employeeId && a.CheckInAt != null)
                .OrderByDescending(a => a.CheckInAt)
                .FirstOrDefaultAsync();

            if (lastRecord?.CheckInLat != null && lastRecord.CheckInAt != null)
            {
                mockGps = geo.IsMockGps(req.Lat, req.Lng,
                    (double)lastRecord.CheckInLat!, (double)lastRecord.CheckInLng!,
                    lastRecord.CheckInAt.Value);
            }
        }

        var jordanTime = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3));
        var checkInTimeOnly = TimeOnly.FromTimeSpan(jordanTime.TimeOfDay);

        int? lateMinutes = null;
        if (!hasAnyToday && employee.Department?.WorkStartTime is { } workStart)
            lateMinutes = MinutesBetween(checkInTimeOnly, workStart);

        var record = new AttendanceRecord
        {
            EmployeeId = employeeId,
            Date = today,
            CheckInAt = DateTimeOffset.UtcNow,
            CheckInLat = (decimal)req.Lat,
            CheckInLng = (decimal)req.Lng,
            BranchId = employee.BranchId,
            IsWithinGeo = isWithinGeo,
            MockGpsFlag = mockGps,
            LateMinutes = lateMinutes,
            DeviceId = req.DeviceId,
            IpAddress = req.IpAddress
        };
        db.AttendanceRecords.Add(record);

        // Smart مغادرة reconciliation: find the most recent approved مغادرة covering this moment.
        //   - returned EARLY (delta < -tol): auto-shrink مغادرة + refund balance + adjust credit (silent)
        //   - returned ON TIME (|delta| ≤ tol): nothing
        //   - returned LATE (delta > +tol): include `extension` in response so mobile can prompt
        object? extension = null;
        var lastApproved = await db.EarlyLeaveRequests
            .Include(r => r.Employee)
            .Where(r => r.EmployeeId == employeeId
                     && r.Date == today
                     && r.Status == EarlyLeaveStatus.Approved
                     && r.StartTime <= checkInTimeOnly)
            .OrderByDescending(r => r.StartTime)
            .FirstOrDefaultAsync();

        if (lastApproved != null)
        {
            // NOTE: do NOT use `TimeOnly - TimeOnly` — that operator wraps to a positive
            // TimeSpan via `+24h` when the right side is later, so an early return
            // (e.g., 15:05 vs end 15:15) reports as 1430 min late instead of -10 min.
            // Use the signed minute-of-day helper instead.
            var deltaMin = MinutesBetween(checkInTimeOnly, lastApproved.EndTime);
            const int tolerance = 2;
            if (deltaMin < -tolerance)
            {
                await ShrinkApprovedEarlyLeaveAsync(lastApproved, newEndTime: checkInTimeOnly);
            }
            else if (deltaMin > tolerance)
            {
                extension = new
                {
                    sourceRequestId = lastApproved.Id,
                    extraMinutes = deltaMin,
                    suggestedStartTime = lastApproved.EndTime.ToString("HH:mm"),
                    suggestedEndTime = checkInTimeOnly.ToString("HH:mm"),
                    kind = lastApproved.Kind.ToString(),
                };
            }
            // |deltaMin| ≤ tolerance: on-time return, nothing to do.
        }

        await db.SaveChangesAsync();
        return Ok(new { record.Id, record.CheckInAt, record.IsWithinGeo, record.MockGpsFlag, extension });
    }

    /// <summary>
    /// Mirrors EarlyLeavesController.ShrinkApprovedLeaveAsync — kept inline here so
    /// the auto-shrink runs in the same EF transaction as the check-in insert.
    /// </summary>
    private async Task ShrinkApprovedEarlyLeaveAsync(EarlyLeaveRequest req, TimeOnly newEndTime)
    {
        // Same TimeOnly-subtraction-wraparound trap as in CheckIn — use the helper.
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

    [HttpPost("check-out")]
    public async Task<IActionResult> CheckOut([FromBody] CheckOutRequest req)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.AppUsers.FindAsync(userId);
        if (user?.EmployeeId == null) return Forbid();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        // Multi-segment: close the LATEST OPEN row, not "today's row".
        var record = await db.AttendanceRecords
            .Include(a => a.Employee).ThenInclude(e => e!.Department)
            .Where(a => a.EmployeeId == user.EmployeeId.Value && a.Date == today && a.CheckOutAt == null)
            .OrderByDescending(a => a.CheckInAt)
            .FirstOrDefaultAsync();

        if (record == null) return BadRequest(new { error = loc["NoCheckInFound"].Value });

        record.CheckOutAt = DateTimeOffset.UtcNow;
        record.CheckOutLat = (decimal)req.Lat;
        record.CheckOutLng = (decimal)req.Lng;

        if (record.Employee?.Department?.WorkEndTime is { } workEnd)
        {
            var jordanTime = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(3));
            var checkOutTime = TimeOnly.FromTimeSpan(jordanTime.TimeOfDay);
            // Computed every check-out; dashboard collapse uses only the LAST closed segment.
            record.CheckOutLateMinutes = MinutesBetween(checkOutTime, workEnd);
        }

        await db.SaveChangesAsync();
        return Ok(new { record.CheckOutAt, record.CheckOutLateMinutes });
    }

    [HttpGet]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> List(
        [FromQuery] Guid? employeeId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] bool? mockGpsOnly,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        var query = db.AttendanceRecords
            .Include(a => a.Employee)
            .AsQueryable();

        if (employeeId.HasValue) query = query.Where(a => a.EmployeeId == employeeId);
        if (from.HasValue) query = query.Where(a => a.Date >= from);
        if (to.HasValue) query = query.Where(a => a.Date <= to);
        if (mockGpsOnly == true) query = query.Where(a => a.MockGpsFlag);

        var total = await query.CountAsync();
        var records = await query
            .OrderByDescending(a => a.Date)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var items = records.Select(a => new
        {
            a.Id, a.EmployeeId, a.Date, a.CheckInAt, a.CheckOutAt,
            a.IsWithinGeo, a.MockGpsFlag, a.LateMinutes, a.CheckOutLateMinutes, a.DeviceId, a.IpAddress,
            employeeName = LanguageExtensions.Localized(
                $"{a.Employee?.FirstNameAr} {a.Employee?.LastNameAr}",
                $"{a.Employee?.FirstNameEn} {a.Employee?.LastNameEn}")
        });

        return Ok(new { total, page, pageSize, items });
    }

    /// <summary>
    /// Returns attendance credits (minutes already addressed via daily salary or leave deductions)
    /// in the given date range. Used by the monthly attendance view to subtract from cumulative
    /// missing minutes per employee.
    /// </summary>
    [HttpGet("credits")]
    public async Task<IActionResult> ListCredits([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var q = db.AttendanceCredits.AsQueryable();
        if (from.HasValue) q = q.Where(c => c.Date >= from);
        if (to.HasValue) q = q.Where(c => c.Date <= to);
        var rows = await q.Select(c => new { c.EmployeeId, c.Date, c.Minutes, c.Mode }).ToListAsync();
        return Ok(rows);
    }

    /// <summary>
    /// Self-service: list the current user's own attendance records.
    /// Mobile app endpoint — derives EmployeeId from JWT, no admin role required.
    /// </summary>
    [HttpGet("me")]
    public async Task<IActionResult> ListMine(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 100)
    {
        var employeeId = await User.GetEmployeeIdAsync(db);
        if (employeeId == null) return Forbid();
        return await List(employeeId, from, to, mockGpsOnly: null, page, pageSize);
    }
}
