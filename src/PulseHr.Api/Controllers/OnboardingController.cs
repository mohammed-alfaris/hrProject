using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// Onboarding template CRUD + per-employee checklist endpoints. Templates are auto-instantiated
/// on every new <see cref="Employee"/> via <see cref="EmployeesController"/>.
/// </summary>
[ApiController]
[Route("api/v1")]
[Authorize(Roles = "SuperAdmin,HRAdmin")]
public class OnboardingController(PulseHrDbContext db) : ControllerBase
{
    public record TemplateRequest(string TitleAr, string TitleEn, string? DescriptionAr, string? DescriptionEn, int SortOrder, int? DueWithinDays, bool IsActive);
    public record ToggleItemRequest(bool IsCompleted, string? Notes);
    public record AddItemRequest(string TitleAr, string TitleEn, DateOnly? DueOn, string? Notes);

    // ── Template management ───────────────────────────────────────────────────────────────────

    [HttpGet("onboarding/templates")]
    public async Task<IActionResult> ListTemplates()
    {
        var rows = await db.OnboardingItemTemplates
            .AsNoTracking()
            .OrderBy(t => t.SortOrder)
            .ToListAsync();
        return Ok(rows);
    }

    [HttpPost("onboarding/templates")]
    public async Task<IActionResult> CreateTemplate([FromBody] TemplateRequest req)
    {
        var t = new OnboardingItemTemplate
        {
            TitleAr = req.TitleAr,
            TitleEn = req.TitleEn,
            DescriptionAr = req.DescriptionAr,
            DescriptionEn = req.DescriptionEn,
            SortOrder = req.SortOrder,
            DueWithinDays = req.DueWithinDays,
            IsActive = req.IsActive,
        };
        db.OnboardingItemTemplates.Add(t);
        await db.SaveChangesAsync();
        return Created($"/api/v1/onboarding/templates/{t.Id}", new { t.Id });
    }

    [HttpPut("onboarding/templates/{id:guid}")]
    public async Task<IActionResult> UpdateTemplate(Guid id, [FromBody] TemplateRequest req)
    {
        var t = await db.OnboardingItemTemplates.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        t.TitleAr = req.TitleAr;
        t.TitleEn = req.TitleEn;
        t.DescriptionAr = req.DescriptionAr;
        t.DescriptionEn = req.DescriptionEn;
        t.SortOrder = req.SortOrder;
        t.DueWithinDays = req.DueWithinDays;
        t.IsActive = req.IsActive;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("onboarding/templates/{id:guid}")]
    public async Task<IActionResult> DeleteTemplate(Guid id)
    {
        var t = await db.OnboardingItemTemplates.FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        db.OnboardingItemTemplates.Remove(t);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ── Per-employee checklist ─────────────────────────────────────────────────────────────────

    [HttpGet("employees/{employeeId:guid}/onboarding")]
    public async Task<IActionResult> ListForEmployee(Guid employeeId)
    {
        var rows = await db.EmployeeOnboardingItems
            .AsNoTracking()
            .Where(i => i.EmployeeId == employeeId)
            .OrderBy(i => i.IsCompleted)
            .ThenBy(i => i.DueOn)
            .ToListAsync();
        return Ok(rows);
    }

    [HttpPost("employees/{employeeId:guid}/onboarding")]
    public async Task<IActionResult> AddItem(Guid employeeId, [FromBody] AddItemRequest req)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId)) return NotFound();
        var item = new EmployeeOnboardingItem
        {
            EmployeeId = employeeId,
            TitleAr = req.TitleAr,
            TitleEn = req.TitleEn,
            DueOn = req.DueOn,
            Notes = req.Notes,
        };
        db.EmployeeOnboardingItems.Add(item);
        await db.SaveChangesAsync();
        return Created($"/api/v1/employees/{employeeId}/onboarding/{item.Id}", new { item.Id });
    }

    [HttpPut("employees/{employeeId:guid}/onboarding/{itemId:guid}")]
    public async Task<IActionResult> ToggleItem(Guid employeeId, Guid itemId, [FromBody] ToggleItemRequest req)
    {
        var item = await db.EmployeeOnboardingItems.FirstOrDefaultAsync(i => i.Id == itemId && i.EmployeeId == employeeId);
        if (item == null) return NotFound();
        item.IsCompleted = req.IsCompleted;
        item.Notes = req.Notes ?? item.Notes;
        item.CompletedAt = req.IsCompleted ? DateTimeOffset.UtcNow : null;
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(uid, out var parsed)) item.CompletedByUserId = req.IsCompleted ? parsed : null;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("employees/{employeeId:guid}/onboarding/{itemId:guid}")]
    public async Task<IActionResult> DeleteItem(Guid employeeId, Guid itemId)
    {
        var item = await db.EmployeeOnboardingItems.FirstOrDefaultAsync(i => i.Id == itemId && i.EmployeeId == employeeId);
        if (item == null) return NotFound();
        db.EmployeeOnboardingItems.Remove(item);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
