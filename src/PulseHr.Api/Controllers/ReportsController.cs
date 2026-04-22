using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Api.Localization;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/reports")]
[Authorize(Roles = "SuperAdmin,HRAdmin")]
public class ReportsController(PulseHrDbContext db) : ControllerBase
{
    [HttpGet("payroll-summary")]
    public async Task<IActionResult> PayrollSummary([FromQuery] int? year)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var runs = await db.PayrollRuns
            .Where(r => r.Year == targetYear)
            .OrderBy(r => r.Month)
            .Select(r => new
            {
                r.Month, r.Year, r.Status,
                r.TotalGross, r.TotalSscEmployee, r.TotalSscEmployer, r.TotalTax, r.TotalNet
            })
            .ToListAsync();

        return Ok(new { year = targetYear, months = runs });
    }

    [HttpGet("headcount")]
    public async Task<IActionResult> Headcount()
    {
        var employees = await db.Employees
            .Include(e => e.Department)
            .Where(e => e.Status == EmployeeStatus.Active)
            .ToListAsync();

        var byDept = employees
            .GroupBy(e => e.Department)
            .Select(g => new
            {
                deptName = LanguageExtensions.Localized(g.Key?.NameAr, g.Key?.NameEn),
                Count = g.Count()
            })
            .ToList();

        var total = employees.Count;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var onLeave = await db.LeaveRequests.CountAsync(r =>
            r.Status == LeaveStatus.Approved &&
            r.StartDate <= today &&
            r.EndDate >= today);

        return Ok(new { total, onLeave, byDepartment = byDept });
    }

    [HttpGet("leave-summary")]
    public async Task<IActionResult> LeaveSummary([FromQuery] int? year)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var requests = await db.LeaveRequests
            .Include(r => r.LeaveType)
            .Where(r => r.StartDate.Year == targetYear && r.Status == LeaveStatus.Approved)
            .ToListAsync();

        var summary = requests
            .GroupBy(r => r.LeaveType)
            .Select(g => new
            {
                typeCode = g.Key?.Code,
                typeName = LanguageExtensions.Localized(g.Key?.NameAr, g.Key?.NameEn),
                TotalRequests = g.Count(),
                TotalDays = g.Sum(r => r.DaysRequested)
            })
            .ToList();

        return Ok(new { year = targetYear, summary });
    }

    [HttpGet("ssc-monthly")]
    public async Task<IActionResult> SscMonthly([FromQuery] int? year)
    {
        var targetYear = year ?? DateTime.UtcNow.Year;
        var data = await db.PayrollRuns
            .Where(r => r.Year == targetYear)
            .OrderBy(r => r.Month)
            .Select(r => new
            {
                r.Month,
                r.TotalSscEmployee,
                r.TotalSscEmployer,
                Total = r.TotalSscEmployee + r.TotalSscEmployer,
                CappedCount = r.Entries.Count(e => e.SscCapApplied)
            })
            .ToListAsync();

        return Ok(new { year = targetYear, months = data });
    }
}
