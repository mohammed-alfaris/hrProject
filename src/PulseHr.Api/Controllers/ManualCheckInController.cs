using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Api.Middleware;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// "Forgot to check in" workflow. Employees submit a request specifying the missed date and times;
/// HR/Manager reviews. On approval, an <see cref="AttendanceRecord"/> is created or back-filled.
/// </summary>
[ApiController]
[Route("api/v1/manual-checkin")]
[Authorize]
public class ManualCheckInController(
    PulseHrDbContext db,
    PulseHr.Application.Notifications.INotificationService notify) : ControllerBase
{
    public record SubmitRequest(DateOnly Date, TimeOnly? CheckInAt, TimeOnly? CheckOutAt, string Reason);
    public record ReviewRequest(string? Note);

    [HttpPost]
    public async Task<IActionResult> Submit([FromBody] SubmitRequest req)
    {
        var empId = await User.GetEmployeeIdAsync(db);
        if (empId == null) return Forbid();
        if (req.CheckInAt == null && req.CheckOutAt == null)
            return BadRequest(new { error = "AtLeastOneTimeRequired" });

        var entity = new ManualCheckInRequest
        {
            EmployeeId = empId.Value,
            Date = req.Date,
            CheckInAt = req.CheckInAt,
            CheckOutAt = req.CheckOutAt,
            Reason = req.Reason,
        };
        db.ManualCheckInRequests.Add(entity);
        await db.SaveChangesAsync();
        return Created($"/api/v1/manual-checkin/{entity.Id}", new { entity.Id });
    }

    [HttpGet("me")]
    public async Task<IActionResult> Mine()
    {
        var empId = await User.GetEmployeeIdAsync(db);
        if (empId == null) return Forbid();
        var rows = await db.ManualCheckInRequests
            .AsNoTracking()
            .Where(r => r.EmployeeId == empId.Value)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();
        return Ok(rows);
    }

    [HttpGet("pending")]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> Pending()
    {
        var rows = await db.ManualCheckInRequests
            .AsNoTracking()
            .Include(r => r.Employee)
            .Where(r => r.Status == ManualCheckInStatus.Pending)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id, r.EmployeeId, r.Date, r.CheckInAt, r.CheckOutAt, r.Reason, r.CreatedAt,
                EmployeeName = r.Employee == null ? null : (r.Employee.FirstNameEn + " " + r.Employee.LastNameEn)
            })
            .ToListAsync();
        return Ok(rows);
    }

    [HttpPut("{id:guid}/approve")]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> Approve(Guid id)
    {
        var req = await db.ManualCheckInRequests.Include(r => r.Employee).FirstOrDefaultAsync(r => r.Id == id);
        if (req == null) return NotFound();
        if (req.Status != ManualCheckInStatus.Pending) return BadRequest(new { error = "AlreadyFinalized" });

        // Apply to the AttendanceRecord
        var record = await db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == req.EmployeeId && a.Date == req.Date);
        var jordanOffset = TimeSpan.FromHours(3);
        DateTimeOffset? CombineToOffset(DateOnly d, TimeOnly? t) =>
            t.HasValue ? new DateTimeOffset(d.Year, d.Month, d.Day, t.Value.Hour, t.Value.Minute, 0, jordanOffset) : null;

        if (record == null)
        {
            var branch = await db.Branches.FirstAsync();
            db.AttendanceRecords.Add(new AttendanceRecord
            {
                EmployeeId = req.EmployeeId,
                Date = req.Date,
                BranchId = branch.Id,
                CheckInAt = CombineToOffset(req.Date, req.CheckInAt),
                CheckOutAt = CombineToOffset(req.Date, req.CheckOutAt),
                IsWithinGeo = true,
                MockGpsFlag = false,
                DeviceId = "MANUAL",
            });
        }
        else
        {
            if (req.CheckInAt.HasValue) record.CheckInAt = CombineToOffset(req.Date, req.CheckInAt);
            if (req.CheckOutAt.HasValue) record.CheckOutAt = CombineToOffset(req.Date, req.CheckOutAt);
        }

        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(uid, out var parsedUid)) req.ReviewedByUserId = parsedUid;
        req.Status = ManualCheckInStatus.Approved;
        req.ReviewedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        await NotifyRequesterAsync(req.EmployeeId,
            PulseHr.Domain.Entities.NotificationKind.ManualCheckInApproved,
            titleAr: "تمت الموافقة على طلب تسجيل الحضور اليدوي",
            titleEn: "Your manual check-in was approved");

        return NoContent();
    }

    [HttpPut("{id:guid}/reject")]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> Reject(Guid id, [FromBody] ReviewRequest body)
    {
        var req = await db.ManualCheckInRequests.FirstOrDefaultAsync(r => r.Id == id);
        if (req == null) return NotFound();
        if (req.Status != ManualCheckInStatus.Pending) return BadRequest(new { error = "AlreadyFinalized" });
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(uid, out var parsed)) req.ReviewedByUserId = parsed;
        req.Status = ManualCheckInStatus.Rejected;
        req.RejectionNote = body.Note;
        req.ReviewedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        await NotifyRequesterAsync(req.EmployeeId,
            PulseHr.Domain.Entities.NotificationKind.ManualCheckInRejected,
            titleAr: "تم رفض طلب تسجيل الحضور اليدوي",
            titleEn: "Your manual check-in was rejected",
            bodyAr: body.Note,
            bodyEn: body.Note);

        return NoContent();
    }

    private async Task NotifyRequesterAsync(Guid employeeId, PulseHr.Domain.Entities.NotificationKind kind,
        string titleAr, string titleEn, string? bodyAr = null, string? bodyEn = null)
    {
        var userId = await db.AppUsers
            .Where(u => u.EmployeeId == employeeId)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync();
        if (userId == null) return;
        await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
        {
            UserId = userId,
            Kind = kind,
            TitleAr = titleAr,
            TitleEn = titleEn,
            BodyAr = bodyAr,
            BodyEn = bodyEn,
            Url = "/attendance",
        });
    }
}
