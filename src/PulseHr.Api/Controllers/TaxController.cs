using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Application.Payroll.Services;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/tax")]
[Authorize]
public class TaxController(PulseHrDbContext db, IncomeTaxService taxSvc) : ControllerBase
{
    [HttpGet("brackets/{year:int}")]
    public async Task<IActionResult> GetBrackets(int year)
    {
        var brackets = await db.TaxBrackets
            .Where(b => b.EffectiveYear == year)
            .OrderBy(b => b.SortOrder)
            .ToListAsync();
        return Ok(brackets);
    }

    [HttpPost("brackets/{year:int}")]
    [Authorize(Roles = "SuperAdmin")]
    public async Task<IActionResult> ReplaceBrackets(int year, [FromBody] List<TaxBracketInput> inputs)
    {
        var existing = await db.TaxBrackets.Where(b => b.EffectiveYear == year).ToListAsync();
        db.TaxBrackets.RemoveRange(existing);

        var brackets = inputs.Select((b, i) => new TaxBracket
        {
            Id = Guid.NewGuid(),
            EffectiveYear = year,
            LowerBound = b.LowerBound,
            UpperBound = b.UpperBound,
            Rate = b.Rate,
            SortOrder = i + 1
        }).ToList();

        db.TaxBrackets.AddRange(brackets);
        await db.SaveChangesAsync();
        return Ok(brackets);
    }

    [HttpGet("exemptions/{year:int}")]
    public async Task<IActionResult> GetExemption(int year)
    {
        var exemption = await db.TaxExemptions
            .Where(e => e.EffectiveYear == year)
            .FirstOrDefaultAsync();
        return exemption == null ? NotFound() : Ok(exemption);
    }

    [HttpPut("exemptions/{year:int}")]
    [Authorize(Roles = "SuperAdmin")]
    public async Task<IActionResult> UpdateExemption(int year, [FromBody] UpdateExemptionRequest req)
    {
        var exemption = await db.TaxExemptions.FirstOrDefaultAsync(e => e.EffectiveYear == year);
        if (exemption == null)
        {
            exemption = new TaxExemption { EffectiveYear = year };
            db.TaxExemptions.Add(exemption);
        }

        exemption.IndividualAmount = req.IndividualAmount;
        exemption.FamilyAmount = req.FamilyAmount;
        await db.SaveChangesAsync();
        return Ok(exemption);
    }

    [HttpPost("simulate")]
    public IActionResult Simulate([FromBody] TaxSimulateRequest req)
    {
        var brackets = req.Brackets.Select(b => new TaxBracketDto(b.LowerBound, b.UpperBound, b.Rate));
        var monthlyTax = taxSvc.CalculateMonthly(req.GrossMonthly, brackets, req.Exemption);

        return Ok(new
        {
            grossMonthly = req.GrossMonthly,
            annualGross = req.GrossMonthly * 12,
            taxableAnnual = Math.Max(0, req.GrossMonthly * 12 - req.Exemption),
            annualTax = monthlyTax * 12,
            monthlyTax,
            effectiveRate = req.GrossMonthly > 0
                ? Math.Round(monthlyTax / req.GrossMonthly * 100, 2)
                : 0
        });
    }
}

public record TaxBracketInput(decimal LowerBound, decimal? UpperBound, decimal Rate);
public record UpdateExemptionRequest(decimal IndividualAmount, decimal? FamilyAmount);
public record TaxSimulateRequest(decimal GrossMonthly, decimal Exemption, List<TaxBracketInput> Brackets);
