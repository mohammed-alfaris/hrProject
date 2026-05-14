using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PulseHr.Api.Localization;
using PulseHr.Api.Middleware;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// مغادرة — early-leave permission requests. Two-step approval: manager (if any) → HR.
/// On full approval, the minutes are deducted from the employee's annual-leave balance
/// (1 day = 480 minutes).
/// </summary>
[ApiController]
[Route("api/v1/early-leaves")]
[Authorize]
public class EarlyLeavesController(
    PulseHrDbContext db,
    IConfiguration config,
    PulseHr.Application.Notifications.INotificationService notify) : ControllerBase
{
    private const int MaxMinutesPerRequest = 180;
    private int MaxMinutesPerMonth => int.TryParse(config["Leaves:MaxEarlyLeaveMinutesPerMonth"], out var v) && v > 0 ? v : 540;

    public record SubmitRequest(DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, string? Reason, EarlyLeaveKind? Kind);
    public record RejectRequest(string? Note);

    [HttpPost("requests")]
    public async Task<IActionResult> Submit([FromBody] SubmitRequest req)
    {
        var employeeId = await User.GetEmployeeIdAsync(db);
        if (employeeId == null) return Forbid();

        if (req.EndTime <= req.StartTime)
            return BadRequest(new { error = "EndTimeMustBeAfterStartTime" });

        var minutes = (int)(req.EndTime - req.StartTime).TotalMinutes;
        if (minutes <= 0 || minutes > MaxMinutesPerRequest)
            return BadRequest(new { error = "MinutesOutOfRange", max = MaxMinutesPerRequest });

        // Per-month cap: sum already-approved/pending مغادرة minutes for the same calendar month.
        var firstOfMonth = new DateOnly(req.Date.Year, req.Date.Month, 1);
        var firstOfNext = firstOfMonth.AddMonths(1);
        var usedThisMonth = await db.EarlyLeaveRequests
            .Where(r => r.EmployeeId == employeeId.Value
                && r.Date >= firstOfMonth && r.Date < firstOfNext
                && r.Status != EarlyLeaveStatus.Rejected)
            .SumAsync(r => (int?)r.Minutes) ?? 0;
        if (usedThisMonth + minutes > MaxMinutesPerMonth)
            return BadRequest(new
            {
                error = "MonthlyCapExceeded",
                cap = MaxMinutesPerMonth,
                usedThisMonth,
                requested = minutes,
            });

        // Phase 15: reject overlapping leaves on the same date. Two leaves can be back-to-back
        // (StartTime == EndTime), but [a.StartTime, a.EndTime) ∩ [req.StartTime, req.EndTime) ≠ ∅ is bad.
        var overlap = await db.EarlyLeaveRequests
            .AnyAsync(r => r.EmployeeId == employeeId.Value
                        && r.Date == req.Date
                        && r.Status != EarlyLeaveStatus.Rejected
                        && r.Status != EarlyLeaveStatus.Cancelled
                        && r.StartTime < req.EndTime
                        && req.StartTime < r.EndTime);
        if (overlap)
            return BadRequest(new { error = "OverlappingLeave" });

        var employee = await db.Employees.FirstAsync(e => e.Id == employeeId.Value);

        // Top-of-chain auto-approval: SuperAdmin, or HRAdmin without a manager, has no one
        // above them — the مغادرة goes straight to Approved and the annual balance is
        // deducted inline (same rule as LeavesController).
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid.TryParse(userIdStr, out var userId);
        var isTopOfChain = role == "SuperAdmin" || (role == "HRAdmin" && employee.ManagerId == null);

        var entity = new EarlyLeaveRequest
        {
            EmployeeId = employee.Id,
            Date = req.Date,
            StartTime = req.StartTime,
            EndTime = req.EndTime,
            Minutes = minutes,
            Reason = req.Reason,
            Kind = req.Kind ?? EarlyLeaveKind.Personal,
            ManagerId = employee.ManagerId,
            // If no manager → skip directly to HR queue (or auto-approve if top-of-chain)
            Status = isTopOfChain
                ? EarlyLeaveStatus.Approved
                : (employee.ManagerId == null ? EarlyLeaveStatus.PendingHr : EarlyLeaveStatus.PendingManager),
            HrApprovedByUserId = isTopOfChain ? userId : null,
            HrApprovedAt = isTopOfChain ? DateTimeOffset.UtcNow : null,
        };
        db.EarlyLeaveRequests.Add(entity);
        if (isTopOfChain)
            await ApplyApprovalEffectsAsync(entity);
        await db.SaveChangesAsync();

        // Notifications:
        //   - Auto-approved (top of chain): tell the requester (themselves).
        //   - PendingManager: tell the manager.
        //   - PendingHr: broadcast to HR (no specific manager).
        if (entity.Status == EarlyLeaveStatus.Approved)
        {
            await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
            {
                UserId = userId,
                Kind = PulseHr.Domain.Entities.NotificationKind.EarlyLeaveApproved,
                TitleAr = "تمت الموافقة على مغادرتك",
                TitleEn = "Your مغادرة was approved",
                Url = "/leaves",
            });
        }
        else if (entity.Status == EarlyLeaveStatus.PendingManager && employee.ManagerId != null)
        {
            var managerUserId = await db.AppUsers
                .Where(u => u.EmployeeId == employee.ManagerId)
                .Select(u => (Guid?)u.Id)
                .FirstOrDefaultAsync();
            if (managerUserId != null)
            {
                await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
                {
                    UserId = managerUserId,
                    Kind = PulseHr.Domain.Entities.NotificationKind.EarlyLeaveRequested,
                    TitleAr = "طلب مغادرة جديد بانتظار موافقتك",
                    TitleEn = "A new مغادرة request is awaiting your approval",
                    Url = "/leaves",
                });
            }
        }
        else if (entity.Status == EarlyLeaveStatus.PendingHr)
        {
            await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
            {
                Role = "SuperAdmin",
                Kind = PulseHr.Domain.Entities.NotificationKind.EarlyLeaveRequested,
                TitleAr = "طلب مغادرة بانتظار موافقة الإدارة",
                TitleEn = "مغادرة request awaiting HR approval",
                Url = "/leaves",
            });
        }

        return Created($"/api/v1/early-leaves/requests/{entity.Id}", Project(entity, employee));
    }

    [HttpGet("me")]
    public async Task<IActionResult> Mine()
    {
        var employeeId = await User.GetEmployeeIdAsync(db);
        if (employeeId == null) return Forbid();
        var rows = await db.EarlyLeaveRequests
            .Include(x => x.Employee)
            .Where(x => x.EmployeeId == employeeId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
        return Ok(rows.Select(x => Project(x, x.Employee!)));
    }

    /// <summary>
    /// Admin/HR view: list all مغادرة requests for a given employee. Mirrors `/me` but takes
    /// an employee id parameter — used by the admin web's employee-profile screen.
    /// </summary>
    [HttpGet("employee/{employeeId:guid}")]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> ForEmployee(Guid employeeId)
    {
        var rows = await db.EarlyLeaveRequests
            .Include(x => x.Employee)
            .Where(x => x.EmployeeId == employeeId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
        return Ok(rows.Select(x => Project(x, x.Employee!)));
    }

    /// <summary>
    /// Admin sweep: list all مغادرة requests across employees in a date range,
    /// with employee + department metadata joined. Powers the admin مغادرات tab
    /// (daily / monthly views). Supports optional department filter.
    /// </summary>
    [HttpGet("list")]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> List(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? employeeId)
    {
        if (to < from) return BadRequest(new { error = "InvalidDateRange" });

        var query = db.EarlyLeaveRequests
            .Include(x => x.Employee).ThenInclude(e => e!.Department)
            .Where(x => x.Date >= from && x.Date <= to);

        if (departmentId is { } d) query = query.Where(x => x.Employee!.DepartmentId == d);
        if (employeeId is { } e)   query = query.Where(x => x.EmployeeId == e);

        var rows = await query.OrderBy(x => x.Date).ThenBy(x => x.StartTime).ToListAsync();

        return Ok(rows.Select(x => new
        {
            x.Id,
            x.EmployeeId,
            employeeName = $"{x.Employee!.FirstNameAr} {x.Employee.LastNameAr}".Trim(),
            employeeNameEn = $"{x.Employee.FirstNameEn} {x.Employee.LastNameEn}".Trim(),
            departmentId = x.Employee.DepartmentId,
            departmentNameAr = x.Employee.Department?.NameAr,
            departmentNameEn = x.Employee.Department?.NameEn,
            x.Date,
            x.StartTime,
            x.EndTime,
            x.Minutes,
            x.Reason,
            kind = x.Kind.ToString(),
            status = x.Status.ToString(),
            x.ActualOutAt,
            x.ActualInAt,
            x.ActualOutInRange,
            x.ActualInInRange,
            // True when the leave's EndTime equals the employee's WorkEnd —
            // i.e., a boundary leave that closes the day. The client uses this
            // to render leave.EndTime as the implicit "return" when no return
            // scan happened (CheckOutAndLeaveOut never produces an ActualInAt).
            isEveningBoundary = x.Employee.Department?.WorkEndTime != null
                             && x.EndTime == x.Employee.Department.WorkEndTime,
        }));
    }

    /// <summary>
    /// Returns requests that the current user is the next approver for:
    /// - As a manager: PendingManager requests where ManagerId = my employee id
    /// - As HR (Role HRAdmin/SuperAdmin): all PendingHr requests
    /// </summary>
    [HttpGet("pending-for-me")]
    public async Task<IActionResult> PendingForMe()
    {
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        var isHr = role == "HRAdmin" || role == "SuperAdmin";
        var myEmployeeId = await User.GetEmployeeIdAsync(db);

        var query = db.EarlyLeaveRequests.Include(x => x.Employee).AsQueryable();
        if (isHr)
        {
            query = query.Where(x =>
                x.Status == EarlyLeaveStatus.PendingHr ||
                (myEmployeeId != null && x.Status == EarlyLeaveStatus.PendingManager && x.ManagerId == myEmployeeId));
        }
        else
        {
            if (myEmployeeId == null) return Ok(Array.Empty<object>());
            query = query.Where(x => x.Status == EarlyLeaveStatus.PendingManager && x.ManagerId == myEmployeeId);
        }
        var rows = await query.OrderBy(x => x.CreatedAt).ToListAsync();
        return Ok(rows.Select(x => Project(x, x.Employee!)));
    }

    [HttpPut("requests/{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id)
    {
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        var isHr = role == "HRAdmin" || role == "SuperAdmin";
        var myEmployeeId = await User.GetEmployeeIdAsync(db);
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid.TryParse(userIdStr, out var userId);

        var req = await db.EarlyLeaveRequests.Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id);
        if (req == null) return NotFound();

        var movedToPendingHr = false;
        var fullyApproved = false;

        if (req.Status == EarlyLeaveStatus.PendingManager)
        {
            // Only the assigned manager can approve this step
            if (myEmployeeId == null || req.ManagerId != myEmployeeId) return Forbid();
            req.Status = EarlyLeaveStatus.PendingHr;
            req.ManagerApprovedAt = DateTimeOffset.UtcNow;
            movedToPendingHr = true;
        }
        else if (req.Status == EarlyLeaveStatus.PendingHr)
        {
            if (!isHr) return Forbid();
            await ApplyApprovalEffectsAsync(req);
            req.Status = EarlyLeaveStatus.Approved;
            req.HrApprovedByUserId = userId;
            req.HrApprovedAt = DateTimeOffset.UtcNow;
            fullyApproved = true;
        }
        else
        {
            return BadRequest(new { error = "AlreadyFinalized" });
        }

        await db.SaveChangesAsync();

        if (movedToPendingHr)
        {
            // Manager approved → ping HR for the final step.
            await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
            {
                Role = "SuperAdmin",
                Kind = PulseHr.Domain.Entities.NotificationKind.EarlyLeaveRequested,
                TitleAr = "طلب مغادرة بانتظار موافقة الإدارة",
                TitleEn = "مغادرة request awaiting HR approval",
                Url = "/leaves",
            });
        }
        else if (fullyApproved)
        {
            // HR approved → tell the requester.
            var requesterUserId = await db.AppUsers
                .Where(u => u.EmployeeId == req.EmployeeId)
                .Select(u => (Guid?)u.Id)
                .FirstOrDefaultAsync();
            if (requesterUserId != null)
            {
                await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
                {
                    UserId = requesterUserId,
                    Kind = PulseHr.Domain.Entities.NotificationKind.EarlyLeaveApproved,
                    TitleAr = "تمت الموافقة على مغادرتك",
                    TitleEn = "Your مغادرة was approved",
                    Url = "/leaves",
                });
            }
        }

        return Ok(Project(req, req.Employee!));
    }

    [HttpPut("requests/{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, [FromBody] RejectRequest body)
    {
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        var isHr = role == "HRAdmin" || role == "SuperAdmin";
        var myEmployeeId = await User.GetEmployeeIdAsync(db);
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid.TryParse(userIdStr, out var userId);

        var req = await db.EarlyLeaveRequests.Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id);
        if (req == null) return NotFound();
        if (req.Status == EarlyLeaveStatus.Approved || req.Status == EarlyLeaveStatus.Rejected)
            return BadRequest(new { error = "AlreadyFinalized" });

        // Authorization: same rule as approval — at the current step
        if (req.Status == EarlyLeaveStatus.PendingManager)
        {
            if (myEmployeeId == null || req.ManagerId != myEmployeeId) return Forbid();
        }
        else if (req.Status == EarlyLeaveStatus.PendingHr)
        {
            if (!isHr) return Forbid();
        }

        req.Status = EarlyLeaveStatus.Rejected;
        req.RejectedAt = DateTimeOffset.UtcNow;
        req.RejectedByUserId = userId;
        req.RejectionNote = body.Note;
        await db.SaveChangesAsync();

        // Notify the requester so they see the reason in their inbox / push.
        var requesterUserId = await db.AppUsers
            .Where(u => u.EmployeeId == req.EmployeeId)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync();
        if (requesterUserId != null)
        {
            await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
            {
                UserId = requesterUserId,
                Kind = PulseHr.Domain.Entities.NotificationKind.EarlyLeaveRejected,
                TitleAr = "تم رفض طلب مغادرتك",
                TitleEn = "Your مغادرة request was rejected",
                BodyAr = body.Note,
                BodyEn = body.Note,
                Url = "/leaves",
            });
        }

        return Ok(Project(req, req.Employee!));
    }

    /// <summary>
    /// Applies the request's minutes to the employee's annual leave balance.
    /// Atomically increments UsedHours. Throws if balance can't cover.
    /// (Personal مغادرة only — Work skips this entirely.)
    /// </summary>
    private async Task ApplyAnnualLeaveDeduction(EarlyLeaveRequest req)
    {
        var year = req.Date.Year;
        var annual = await db.LeaveTypes.FirstAsync(l => l.Code == "ANNUAL");
        var bal = await db.LeaveBalances
            .FirstOrDefaultAsync(b => b.EmployeeId == req.EmployeeId && b.LeaveTypeId == annual.Id && b.Year == year)
            ?? new LeaveBalance
            {
                EmployeeId = req.EmployeeId,
                LeaveTypeId = annual.Id,
                Year = year,
                EntitledHours = annual.MaxDays * 8m,
                UsedHours = 0,
            };
        if (!db.Entry(bal).IsKeySet) db.LeaveBalances.Add(bal);

        var deductHours = (decimal)req.Minutes / 60m;
        if (bal.RemainingHours < deductHours)
            throw new InvalidOperationException("InsufficientAnnualLeaveBalance");
        bal.UsedHours += deductHours;
    }

    /// <summary>
    /// Applies the post-approval side effects (Personal: balance + credit; Work: credit only).
    /// Single call site for both Submit-top-of-chain and Approve HR-step.
    /// </summary>
    private async Task ApplyApprovalEffectsAsync(EarlyLeaveRequest req)
    {
        if (req.Kind == EarlyLeaveKind.Personal)
            await ApplyAnnualLeaveDeduction(req);

        // Both kinds get an attendance credit so the absent minutes don't double-count
        // as "missing" on the dashboard.
        db.AttendanceCredits.Add(new AttendanceCredit
        {
            EmployeeId = req.EmployeeId,
            Date = req.Date,
            Minutes = req.Minutes,
            Mode = req.Kind == EarlyLeaveKind.Personal ? "leave" : "work",
        });
    }

    /// <summary>
    /// Reconciliation when an employee returns EARLY from an approved مغادرة.
    /// Shrinks the مغادرة to the actual minutes used, refunds the unused balance
    /// (Personal only — Work didn't deduct), and adjusts the matching credit.
    /// Called from AttendanceController.CheckIn.
    /// </summary>
    public async Task ShrinkApprovedLeaveAsync(EarlyLeaveRequest req, TimeOnly newEndTime)
    {
        // TimeOnly subtraction wraps to a positive 24h-shifted span when right > left.
        // Compute signed minute-of-day diff manually.
        var newMinutes = (newEndTime.Hour * 60 + newEndTime.Minute) - (req.StartTime.Hour * 60 + req.StartTime.Minute);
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

    /// <summary>
    /// Phase 15: cancel an Approved مغادرة that was never scanned. Allowed for the request owner
    /// (employee mobile) or admins (SuperAdmin / HRAdmin). Refunds Personal balance + deletes
    /// the matching AttendanceCredit. Returns 409 if either ActualOutAt or ActualInAt is non-null.
    /// </summary>
    [HttpPost("{id}/cancel")]
    public async Task<IActionResult> Cancel(Guid id)
    {
        var req = await db.EarlyLeaveRequests.FirstOrDefaultAsync(r => r.Id == id);
        if (req == null) return NotFound();

        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        var isAdmin = role == "SuperAdmin" || role == "HRAdmin";
        var myEmployeeId = await User.GetEmployeeIdAsync(db);
        var isOwner = myEmployeeId.HasValue && req.EmployeeId == myEmployeeId.Value;
        if (!isAdmin && !isOwner) return Forbid();

        if (req.Status != EarlyLeaveStatus.Approved)
            return BadRequest(new { error = "OnlyApprovedCanCancel" });
        if (req.ActualOutAt != null || req.ActualInAt != null)
            return Conflict(new { error = "CannotCancelTakenLeave" });

        req.Status = EarlyLeaveStatus.Cancelled;
        req.RejectedAt = DateTimeOffset.UtcNow;   // reuse the timestamp field for "finalized at"

        // Refund Personal balance.
        if (req.Kind == EarlyLeaveKind.Personal)
        {
            var bal = await db.LeaveBalances.Include(b => b.LeaveType)
                .FirstOrDefaultAsync(b => b.EmployeeId == req.EmployeeId
                                       && b.LeaveType!.Code == "ANNUAL"
                                       && b.Year == req.Date.Year);
            if (bal != null) bal.UsedHours -= req.Minutes / 60m;
        }

        // Delete matching AttendanceCredit row(s) for this date+mode.
        var mode = req.Kind == EarlyLeaveKind.Personal ? "leave" : "work";
        var credits = await db.AttendanceCredits
            .Where(c => c.EmployeeId == req.EmployeeId && c.Date == req.Date && c.Mode == mode)
            .ToListAsync();
        if (credits.Count > 0) db.AttendanceCredits.RemoveRange(credits);

        await db.SaveChangesAsync();
        return Ok(Project(req, await db.Employees.FirstAsync(e => e.Id == req.EmployeeId)));
    }

    /// <summary>
    /// Phase 15: admin marks an unused Approved مغادرة as taken (employee forgot to scan).
    /// Sets ActualOutAt = leave.StartTime, ActualInAt = leave.EndTime in Jordan local time on the leave date.
    /// Geo fields stay NULL (no real scan happened) — admin row will show "Manual" instead of two badges.
    /// No balance impact — it was already deducted on approval.
    /// </summary>
    [HttpPost("{id}/mark-taken")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> MarkTaken(Guid id)
    {
        var req = await db.EarlyLeaveRequests.Include(r => r.Employee).FirstOrDefaultAsync(r => r.Id == id);
        if (req == null) return NotFound();
        if (req.Status != EarlyLeaveStatus.Approved)
            return BadRequest(new { error = "OnlyApprovedCanBeMarkedTaken" });
        if (req.ActualOutAt != null || req.ActualInAt != null)
            return Conflict(new { error = "AlreadyHasActualTimes" });

        // Build Jordan-time DateTimeOffsets for the leave's start/end on its date.
        var jordanOffset = TimeSpan.FromHours(3);
        req.ActualOutAt = new DateTimeOffset(
            req.Date.Year, req.Date.Month, req.Date.Day,
            req.StartTime.Hour, req.StartTime.Minute, 0, jordanOffset);
        req.ActualInAt = new DateTimeOffset(
            req.Date.Year, req.Date.Month, req.Date.Day,
            req.EndTime.Hour, req.EndTime.Minute, 0, jordanOffset);
        // Geo + InRange fields intentionally left NULL — UI distinguishes manual marks.

        await db.SaveChangesAsync();

        // Heads-up to the requester: their unused مغادرة was marked taken by an admin.
        var requesterUserId = await db.AppUsers
            .Where(u => u.EmployeeId == req.EmployeeId)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync();
        if (requesterUserId != null)
        {
            await notify.NotifyAsync(new PulseHr.Application.Notifications.NotificationPayload
            {
                UserId = requesterUserId,
                Kind = PulseHr.Domain.Entities.NotificationKind.EarlyLeaveMarkedTaken,
                TitleAr = "تم تسجيل مغادرتك كمأخوذة",
                TitleEn = "Your مغادرة was marked as taken",
                Url = "/leaves",
            });
        }

        return Ok(Project(req, req.Employee!));
    }

    private static object Project(EarlyLeaveRequest x, Employee emp) => new
    {
        x.Id,
        x.EmployeeId,
        employeeName = $"{emp.FirstNameAr} {emp.LastNameAr}".Trim(),
        employeeNameEn = $"{emp.FirstNameEn} {emp.LastNameEn}".Trim(),
        x.Date,
        x.StartTime,
        x.EndTime,
        x.Minutes,
        x.Reason,
        kind = x.Kind.ToString(),
        status = x.Status.ToString(),
        x.ManagerId,
        x.ManagerApprovedAt,
        x.HrApprovedAt,
        x.RejectedAt,
        x.RejectionNote,
        x.ActualOutAt,
        x.ActualInAt,
        x.ActualOutInRange,
        x.ActualInInRange,
        x.CreatedAt,
    };
}
