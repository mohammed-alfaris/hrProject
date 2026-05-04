using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Resources;
using PulseHr.Application.Leaves.Services;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// One-shot off-boarding: marks the employee terminated, deactivates the active contract,
/// optionally pays out unused annual-leave (encashment), records the end-of-service gratuity
/// as a final adjustment, and disables the linked AppUser. All in a single transaction.
/// </summary>
[ApiController]
[Route("api/v1/employees/{id:guid}/terminate")]
[Authorize(Roles = "SuperAdmin,HRAdmin")]
public class TerminationController(
    PulseHrDbContext db,
    LeaveBalanceService leaveSvc,
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    public record TerminateRequest(
        DateOnly TerminationDate,
        string? Reason,
        bool EncashUnusedAnnualLeave = true);

    public record TerminationResult(
        decimal EosGratuity,
        decimal LeaveEncashment,
        decimal TotalPayout,
        string Currency = "JOD");

    [HttpPost]
    public async Task<IActionResult> Terminate(Guid id, [FromBody] TerminateRequest req)
    {
        var emp = await db.Employees
            .Include(e => e.Contracts)
            .Include(e => e.SalaryStructures)
            .FirstOrDefaultAsync(e => e.Id == id);
        if (emp == null) return NotFound(new { error = loc["EmployeeNotFound"].Value });

        if (emp.Status == EmployeeStatus.Terminated)
            return BadRequest(new { error = loc["EmployeeAlreadyTerminated"].Value });
        if (req.TerminationDate < emp.HireDate)
            return BadRequest(new { error = loc["TerminationBeforeHireDate"].Value });

        await using var tx = await db.Database.BeginTransactionAsync();

        // 1. End-of-service gratuity (Art. 32) — only for non-SSC-exempt employees
        decimal eos = 0m;
        if (!emp.IsSscExempt)
        {
            var lastSalary = emp.SalaryStructures
                .OrderByDescending(s => s.EffectiveFrom)
                .FirstOrDefault();
            if (lastSalary != null)
                eos = leaveSvc.CalculateEosGratuity(lastSalary.BasicSalary, emp.HireDate, req.TerminationDate);
        }

        // 2. Unused annual-leave encashment for the year of termination (employee's daily basic × remaining)
        decimal encashment = 0m;
        if (req.EncashUnusedAnnualLeave)
        {
            var annualType = await db.LeaveTypes.FirstOrDefaultAsync(l => l.Code == "ANNUAL");
            if (annualType != null)
            {
                var bal = await db.LeaveBalances.FirstOrDefaultAsync(b =>
                    b.EmployeeId == id && b.LeaveTypeId == annualType.Id && b.Year == req.TerminationDate.Year);
                var remaining = bal == null ? 0m : Math.Max(0m, bal.EntitledDays - bal.UsedDays);
                if (remaining > 0)
                {
                    var lastSalary = emp.SalaryStructures
                        .OrderByDescending(s => s.EffectiveFrom)
                        .FirstOrDefault();
                    var daily = lastSalary == null ? 0m : lastSalary.BasicSalary / 30m;
                    encashment = Math.Round(daily * remaining, 3, MidpointRounding.AwayFromZero);
                    // Mark all remaining days as used so the balance reads zero post-termination
                    if (bal != null) bal.UsedHours = bal.EntitledHours;
                }
            }
        }

        // 3. Record both as bonus adjustments applied in the termination month — payroll picks them up
        var month = req.TerminationDate.Month;
        var year = req.TerminationDate.Year;
        if (eos > 0m)
        {
            db.EmployeeAdjustments.Add(new EmployeeAdjustment
            {
                EmployeeId = id,
                Type = AdjustmentType.Bonus,
                NameAr = "مكافأة نهاية الخدمة",
                NameEn = "End-of-Service Gratuity",
                Amount = eos,
                ApplicableMonth = month,
                ApplicableYear = year,
                IsRecurring = false,
                Notes = req.Reason,
            });
        }
        if (encashment > 0m)
        {
            db.EmployeeAdjustments.Add(new EmployeeAdjustment
            {
                EmployeeId = id,
                Type = AdjustmentType.Bonus,
                NameAr = "بدل إجازات غير مستخدمة",
                NameEn = "Unused Leave Encashment",
                Amount = encashment,
                ApplicableMonth = month,
                ApplicableYear = year,
                IsRecurring = false,
                Notes = req.Reason,
            });
        }

        // 4. Deactivate the active contract
        foreach (var c in emp.Contracts.Where(c => c.IsActive))
        {
            c.IsActive = false;
            c.EndDate = req.TerminationDate;
        }

        // 5. Mark employee terminated
        emp.Status = EmployeeStatus.Terminated;
        emp.TerminationDate = req.TerminationDate;
        emp.UpdatedAt = DateTimeOffset.UtcNow;

        // 6. Deactivate the linked AppUser (if any) and revoke their refresh tokens
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.EmployeeId == id);
        if (user != null)
        {
            user.IsActive = false;
            await db.RefreshTokens
                .Where(r => r.UserId == user.Id && r.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, DateTimeOffset.UtcNow));
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return Ok(new TerminationResult(eos, encashment, eos + encashment));
    }
}
