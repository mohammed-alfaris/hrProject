using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Localization;
using PulseHr.Api.Resources;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/ssc")]
[Authorize]
public class SscController(PulseHrDbContext db, IStringLocalizer<SharedResources> loc) : ControllerBase
{
    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings()
    {
        var settings = await db.SscSettings
            .OrderByDescending(s => s.EffectiveYear)
            .ToListAsync();
        return Ok(settings);
    }

    [HttpPut("settings/{id:guid}")]
    [Authorize(Roles = "SuperAdmin")]
    public async Task<IActionResult> UpdateSettings(Guid id, [FromBody] UpdateSscSettingsRequest req)
    {
        var settings = await db.SscSettings.FindAsync(id);
        if (settings == null) return NotFound(new { error = loc["SscSettingsNotFound"].Value });

        settings.EmployeeRate = req.EmployeeRate;
        settings.EmployerRate = req.EmployerRate;
        settings.MonthlyCapJod = req.MonthlyCapJod;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("report/{year:int}/{month:int}")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> GetReport(int year, int month)
    {
        var run = await db.PayrollRuns
            .Include(r => r.Entries).ThenInclude(e => e.Employee)
            .FirstOrDefaultAsync(r => r.Year == year && r.Month == month);

        if (run == null) return NotFound(new { error = loc["PayrollRunNotFound"].Value });

        var entries = run.Entries.Select(e => new
        {
            e.EmployeeId,
            employeeName = LanguageExtensions.Localized(
                $"{e.Employee?.FirstNameAr} {e.Employee?.LastNameAr}",
                $"{e.Employee?.FirstNameEn} {e.Employee?.LastNameEn}"),
            e.GrossSalary, e.SscBase,
            e.SscEmployeeShare, e.SscEmployerShare,
            TotalSsc = e.SscEmployeeShare + e.SscEmployerShare,
            e.SscCapApplied
        }).ToList();

        return Ok(new
        {
            year, month,
            totalEmployeeShare = run.TotalSscEmployee,
            totalEmployerShare = run.TotalSscEmployer,
            totalSsc = run.TotalSscEmployee + run.TotalSscEmployer,
            cappedEmployeeCount = entries.Count(e => e.SscCapApplied),
            entries
        });
    }
}

public record UpdateSscSettingsRequest(decimal EmployeeRate, decimal EmployerRate, decimal MonthlyCapJod);
