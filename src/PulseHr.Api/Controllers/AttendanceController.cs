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
public class AttendanceController(
    PulseHrDbContext db,
    GeofenceService geo,
    PulseHr.Api.Services.AttendanceClassifierService classifier,
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    public record CheckInRequest(double Lat, double Lng, string? DeviceId, string? IpAddress);
    public record CheckOutRequest(double Lat, double Lng);

    /// <summary>
    /// Phase 15: GPS-only fallback (mobile is QR-only normally). Re-routes through the
    /// classifier service so behavior matches QR exactly. Geofence checked against the
    /// employee's home branch.
    /// </summary>
    [HttpPost("check-in")]
    public async Task<IActionResult> CheckIn([FromBody] CheckInRequest req)
        => await Punch(req.Lat, req.Lng, req.DeviceId, req.IpAddress);

    [HttpPost("check-out")]
    public async Task<IActionResult> CheckOut([FromBody] CheckOutRequest req)
        => await Punch(req.Lat, req.Lng, deviceId: null, ipAddress: null);

    private async Task<IActionResult> Punch(double lat, double lng, string? deviceId, string? ipAddress)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.AppUsers.FindAsync(userId);
        if (user?.EmployeeId == null) return Forbid();

        var employee = await db.Employees
            .Include(e => e.Branch)
            .FirstAsync(e => e.Id == user.EmployeeId.Value);
        if (employee.Branch == null)
            return BadRequest(new { error = "NoBranch" });

        var result = await classifier.ClassifyAndApplyAsync(
            employee.Id, lat, lng, employee.Branch, deviceId, ipAddress, DateTimeOffset.UtcNow);

        if (result.Error is not null)
            return result.Error switch
            {
                "OutsideGeofence" => StatusCode(StatusCodes.Status403Forbidden, new { error = "OutsideGeofence" }),
                "OnFullDayLeave"  => StatusCode(StatusCodes.Status409Conflict, new { error = "OnFullDayLeave" }),
                "AlreadyCheckedOut" => StatusCode(StatusCodes.Status409Conflict, new { error = "AlreadyCheckedOut" }),
                "NoSchedule" => BadRequest(new { error = "NoSchedule" }),
                _ => BadRequest(new { error = result.Error }),
            };

        return Ok(new
        {
            action = result.Outcome.ToString(),
            record = result.Record == null ? null : new
            {
                result.Record.Id, result.Record.CheckInAt, result.Record.CheckOutAt,
                result.Record.IsWithinGeo, result.Record.IsCheckOutWithinGeo, result.Record.MockGpsFlag,
            },
            leave = result.Leave == null ? null : new
            {
                result.Leave.Id,
                StartTime = result.Leave.StartTime.ToString("HH:mm"),
                EndTime = result.Leave.EndTime.ToString("HH:mm"),
                result.Leave.ActualOutAt, result.Leave.ActualInAt,
                result.Leave.ActualOutInRange, result.Leave.ActualInInRange,
            },
            extension = result.Extension,
            shrinkApplied = result.ShrinkApplied,
        });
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
                .ThenInclude(e => e!.Department)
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

        // Pull approved leaves for the same range so we can derive effective missing per day.
        var minDate = records.Count > 0 ? records.Min(r => r.Date) : (from ?? DateOnly.FromDateTime(DateTime.UtcNow));
        var maxDate = records.Count > 0 ? records.Max(r => r.Date) : (to ?? DateOnly.FromDateTime(DateTime.UtcNow));
        var empIds = records.Select(r => r.EmployeeId).Distinct().ToList();
        var leaves = await db.EarlyLeaveRequests
            .Where(l => empIds.Contains(l.EmployeeId)
                     && l.Date >= minDate && l.Date <= maxDate
                     && l.Status == EarlyLeaveStatus.Approved)
            .ToListAsync();

        var items = records.Select(a =>
        {
            var dayLeaves = leaves.Where(l => l.EmployeeId == a.EmployeeId && l.Date == a.Date).ToList();
            var ws = a.Employee?.Department?.WorkStartTime;
            var we = a.Employee?.Department?.WorkEndTime;
            var b = PulseHr.Api.Services.AttendanceMath.Compute(a, dayLeaves, ws, we);
            return new
            {
                a.Id, a.EmployeeId, a.Date, a.CheckInAt, a.CheckOutAt,
                a.IsWithinGeo, a.IsCheckOutWithinGeo, a.MockGpsFlag, a.DeviceId, a.IpAddress,
                LateMinutes = b.Late,
                EarlyMinutes = b.Early,
                LeaveOverrunMinutes = b.LeaveOverrun,
                EffectiveMissing = b.Effective,
                Leaves = dayLeaves.Select(l => new {
                    l.Id, StartTime = l.StartTime.ToString("HH:mm"), EndTime = l.EndTime.ToString("HH:mm"),
                    l.Minutes, l.Kind, l.Status,
                    l.ActualOutAt, l.ActualInAt, l.ActualOutInRange, l.ActualInInRange,
                }),
                employeeName = LanguageExtensions.Localized(
                    $"{a.Employee?.FirstNameAr} {a.Employee?.LastNameAr}",
                    $"{a.Employee?.FirstNameEn} {a.Employee?.LastNameEn}")
            };
        });

        return Ok(new { total, page, pageSize, items });
    }

    /// <summary>
    /// Returns attendance credits (minutes already addressed via daily salary or leave deductions)
    /// in the given date range. Used by payroll bookkeeping; the dashboard no longer uses these
    /// for missing-minutes math (that's now derived from leaves directly).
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

    /// <summary>Self-service: list the current user's own attendance records.</summary>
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

    /// <summary>
    /// Phase 15: returns the employee's current state for the mobile home card —
    /// state-machine value plus today's record + active/upcoming leaves.
    /// </summary>
    [HttpGet("me/today-context")]
    public async Task<IActionResult> TodayContext()
    {
        var employeeId = await User.GetEmployeeIdAsync(db);
        if (employeeId == null) return Forbid();

        var nowUtc = DateTimeOffset.UtcNow;
        var nowJordan = nowUtc.ToOffset(TimeSpan.FromHours(3));
        var today = DateOnly.FromDateTime(nowJordan.DateTime);

        var record = await db.AttendanceRecords
            .FirstOrDefaultAsync(a => a.EmployeeId == employeeId && a.Date == today);
        var leaves = await db.EarlyLeaveRequests
            .Where(l => l.EmployeeId == employeeId && l.Date == today
                     && (l.Status == EarlyLeaveStatus.Approved || l.Status == EarlyLeaveStatus.Cancelled))
            .OrderBy(l => l.StartTime)
            .ToListAsync();

        // Derive state.
        string state;
        if (record == null || record.CheckInAt == null) state = "NotCheckedIn";
        else if (record.CheckOutAt != null) state = "Done";
        else if (leaves.Any(l => l.Status == EarlyLeaveStatus.Approved && l.ActualOutAt != null && l.ActualInAt == null))
            state = "OnLeave";
        else state = "Working";

        return Ok(new
        {
            state,
            record = record == null ? null : new
            {
                record.Id, record.CheckInAt, record.CheckOutAt,
                record.IsWithinGeo, record.IsCheckOutWithinGeo, record.MockGpsFlag,
            },
            leaves = leaves.Select(l => new
            {
                l.Id, StartTime = l.StartTime.ToString("HH:mm"), EndTime = l.EndTime.ToString("HH:mm"),
                l.Minutes, l.Kind, l.Status,
                l.ActualOutAt, l.ActualInAt, l.ActualOutInRange, l.ActualInInRange,
                ScanState =
                    l.Status == EarlyLeaveStatus.Cancelled ? "Cancelled" :
                    l.ActualOutAt == null && l.ActualInAt == null ? "NotScanned" :
                    l.ActualInAt == null ? "ScannedOut" : "Returned",
            }),
            now = nowJordan,
        });
    }
}
