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
public class EarlyLeavesController(PulseHrDbContext db, IConfiguration config) : ControllerBase
{
    private const int MaxMinutesPerRequest = 180;
    private int MaxMinutesPerMonth => int.TryParse(config["Leaves:MaxEarlyLeaveMinutesPerMonth"], out var v) && v > 0 ? v : 540;

    public record SubmitRequest(DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, string? Reason);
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
        {
            await ApplyAnnualLeaveDeduction(entity);
            // Credit the attendance dashboard so the same minutes aren't double-counted
            // as "missing" once the employee checks out early on this date.
            db.AttendanceCredits.Add(new AttendanceCredit
            {
                EmployeeId = entity.EmployeeId,
                Date = entity.Date,
                Minutes = entity.Minutes,
                Mode = "leave",
            });
        }
        await db.SaveChangesAsync();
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

        if (req.Status == EarlyLeaveStatus.PendingManager)
        {
            // Only the assigned manager can approve this step
            if (myEmployeeId == null || req.ManagerId != myEmployeeId) return Forbid();
            req.Status = EarlyLeaveStatus.PendingHr;
            req.ManagerApprovedAt = DateTimeOffset.UtcNow;
        }
        else if (req.Status == EarlyLeaveStatus.PendingHr)
        {
            if (!isHr) return Forbid();
            // Apply deduction now (currently always AnnualLeave per Phase-2 spec)
            await ApplyAnnualLeaveDeduction(req);
            // Credit the attendance dashboard so the same minutes aren't double-counted
            // as "missing" once the employee checks out early on this date.
            db.AttendanceCredits.Add(new AttendanceCredit
            {
                EmployeeId = req.EmployeeId,
                Date = req.Date,
                Minutes = req.Minutes,
                Mode = "leave",
            });
            req.Status = EarlyLeaveStatus.Approved;
            req.HrApprovedByUserId = userId;
            req.HrApprovedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            return BadRequest(new { error = "AlreadyFinalized" });
        }

        await db.SaveChangesAsync();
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
        return Ok(Project(req, req.Employee!));
    }

    /// <summary>
    /// Applies the request's minutes to the employee's annual leave balance.
    /// Atomically increments UsedDays. Throws if balance can't cover.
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
                EntitledDays = annual.MaxDays,
                UsedDays = 0,
            };
        if (!db.Entry(bal).IsKeySet) db.LeaveBalances.Add(bal);

        var deductDays = (decimal)req.Minutes / 480m;
        if (bal.RemainingDays < deductDays)
            throw new InvalidOperationException("InsufficientAnnualLeaveBalance");
        bal.UsedDays += deductDays;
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
        status = x.Status.ToString(),
        x.ManagerId,
        x.ManagerApprovedAt,
        x.HrApprovedAt,
        x.RejectedAt,
        x.RejectionNote,
        x.CreatedAt,
    };
}
