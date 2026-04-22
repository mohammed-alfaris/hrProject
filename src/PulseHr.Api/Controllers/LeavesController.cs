using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Localization;
using PulseHr.Api.Resources;
using PulseHr.Application.Leaves.Services;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/leaves")]
[Authorize]
public class LeavesController(PulseHrDbContext db, LeaveBalanceService leaveSvc,
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    [HttpGet("balance/{employeeId:guid}")]
    public async Task<IActionResult> GetBalance(Guid employeeId, [FromQuery] int? year)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var balances = await db.LeaveBalances
            .Include(b => b.LeaveType)
            .Where(b => b.EmployeeId == employeeId && b.Year == targetYear)
            .ToListAsync();

        return Ok(balances.Select(b => new
        {
            b.Id, b.LeaveTypeId, b.Year, b.EntitledDays, b.UsedDays, b.RemainingDays,
            LeaveType = b.LeaveType == null ? null : new
            {
                b.LeaveType.Code,
                name = LanguageExtensions.Localized(b.LeaveType.NameAr, b.LeaveType.NameEn),
                b.LeaveType.NameAr, b.LeaveType.NameEn,
                b.LeaveType.IsPaid
            }
        }));
    }

    [HttpGet("requests")]
    public async Task<IActionResult> ListRequests(
        [FromQuery] LeaveStatus? status,
        [FromQuery] Guid? employeeId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var query = db.LeaveRequests
            .Include(r => r.Employee)
            .Include(r => r.LeaveType)
            .AsQueryable();

        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var role = User.FindFirstValue(ClaimTypes.Role);

        if (role == "Employee")
        {
            var user = await db.AppUsers.FindAsync(userId);
            if (user?.EmployeeId == null) return Forbid();
            query = query.Where(r => r.EmployeeId == user.EmployeeId.Value);
        }
        else if (employeeId.HasValue)
        {
            query = query.Where(r => r.EmployeeId == employeeId);
        }

        if (status.HasValue) query = query.Where(r => r.Status == status);

        var total = await query.CountAsync();
        var requests = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var items = requests.Select(r => new
        {
            r.Id, r.EmployeeId, r.StartDate, r.EndDate, r.DaysRequested,
            r.Reason, r.Status, r.CreatedAt, r.ApprovedAt, r.RejectionNote,
            employeeName = LanguageExtensions.Localized(
                $"{r.Employee?.FirstNameAr} {r.Employee?.LastNameAr}",
                $"{r.Employee?.FirstNameEn} {r.Employee?.LastNameEn}"),
            LeaveType = r.LeaveType == null ? null : new
            {
                r.LeaveType.Code,
                name = LanguageExtensions.Localized(r.LeaveType.NameAr, r.LeaveType.NameEn)
            }
        });

        return Ok(new { total, page, pageSize, items });
    }

    [HttpPost("requests")]
    public async Task<IActionResult> SubmitRequest([FromBody] SubmitLeaveRequest req)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.AppUsers.FindAsync(userId);
        if (user?.EmployeeId == null) return Forbid();

        var employeeId = user.EmployeeId.Value;
        var year = req.StartDate.Year;

        var balance = await db.LeaveBalances.FirstOrDefaultAsync(b =>
            b.EmployeeId == employeeId && b.LeaveTypeId == req.LeaveTypeId && b.Year == year);

        if (balance == null || balance.RemainingDays < req.DaysRequested)
            return BadRequest(new { error = loc["InsufficientLeaveBalance"].Value });

        var leaveRequest = new LeaveRequest
        {
            EmployeeId = employeeId,
            LeaveTypeId = req.LeaveTypeId,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            DaysRequested = req.DaysRequested,
            Reason = req.Reason,
            Status = LeaveStatus.Pending
        };

        db.LeaveRequests.Add(leaveRequest);
        await db.SaveChangesAsync();
        return Created($"/api/v1/leaves/requests/{leaveRequest.Id}", new { leaveRequest.Id });
    }

    [HttpPut("requests/{id:guid}/approve")]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> Approve(Guid id)
    {
        var request = await db.LeaveRequests.FindAsync(id);
        if (request == null) return NotFound(new { error = loc["LeaveRequestNotFound"].Value });
        if (request.Status != LeaveStatus.Pending)
            return BadRequest(new { error = loc["LeaveRequestNotPending"].Value });

        var approverId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var balance = await db.LeaveBalances.FirstOrDefaultAsync(b =>
            b.EmployeeId == request.EmployeeId &&
            b.LeaveTypeId == request.LeaveTypeId &&
            b.Year == request.StartDate.Year);

        if (balance != null)
            balance.UsedDays += request.DaysRequested;

        request.Status = LeaveStatus.Approved;
        request.ApprovedBy = approverId;
        request.ApprovedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("requests/{id:guid}/reject")]
    [Authorize(Roles = "SuperAdmin,HRAdmin,Manager")]
    public async Task<IActionResult> Reject(Guid id, [FromBody] RejectLeaveRequest req)
    {
        var request = await db.LeaveRequests.FindAsync(id);
        if (request == null) return NotFound(new { error = loc["LeaveRequestNotFound"].Value });
        if (request.Status != LeaveStatus.Pending)
            return BadRequest(new { error = loc["LeaveRequestNotPending"].Value });

        request.Status = LeaveStatus.Rejected;
        request.RejectionNote = req.Note;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("types")]
    public async Task<IActionResult> GetLeaveTypes()
    {
        var types = await db.LeaveTypes.ToListAsync();
        return Ok(types.Select(t => new
        {
            t.Id, t.Code,
            name = LanguageExtensions.Localized(t.NameAr, t.NameEn),
            t.NameAr, t.NameEn, t.IsPaid, t.MaxDays, t.HalfPayAfterDays
        }));
    }

    [HttpPost("balance/initialize/{employeeId:guid}")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> InitializeBalance(Guid employeeId, [FromQuery] int? year)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var employee = await db.Employees.FindAsync(employeeId);
        if (employee == null) return NotFound(new { error = loc["EmployeeNotFound"].Value });

        var leaveTypes = await db.LeaveTypes.ToListAsync();
        var annualEntitlement = leaveSvc.GetAnnualEntitlement(employee.HireDate, targetYear);

        foreach (var lt in leaveTypes)
        {
            if (await db.LeaveBalances.AnyAsync(b =>
                b.EmployeeId == employeeId && b.LeaveTypeId == lt.Id && b.Year == targetYear))
                continue;

            var entitled = lt.Code switch
            {
                "ANNUAL" => (decimal)annualEntitlement,
                _ => (decimal)lt.MaxDays
            };

            db.LeaveBalances.Add(new LeaveBalance
            {
                EmployeeId = employeeId,
                LeaveTypeId = lt.Id,
                Year = targetYear,
                EntitledDays = entitled,
                UsedDays = 0
            });
        }

        await db.SaveChangesAsync();
        return NoContent();
    }
}

public record SubmitLeaveRequest(Guid LeaveTypeId, DateOnly StartDate, DateOnly EndDate, decimal DaysRequested, string? Reason);
public record RejectLeaveRequest(string? Note);
