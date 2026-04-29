using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Api.Middleware;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// Leave-approval delegation: when manager A is on vacation they can hand approval power to
/// manager B for a date range. Approval flows fall back to the delegate when active.
/// </summary>
[ApiController]
[Route("api/v1/leave-delegations")]
[Authorize]
public class LeaveDelegationsController(PulseHrDbContext db) : ControllerBase
{
    public record CreateRequest(Guid ToManagerEmployeeId, DateOnly StartDate, DateOnly EndDate, string? Reason);

    /// <summary>List active delegations created by the current user (i.e. they're delegating away).</summary>
    [HttpGet("mine")]
    public async Task<IActionResult> Mine()
    {
        var fromId = await User.GetEmployeeIdAsync(db);
        if (fromId == null) return Forbid();
        var rows = await db.LeaveDelegations
            .AsNoTracking()
            .Include(d => d.ToManager)
            .Where(d => d.FromManagerEmployeeId == fromId.Value)
            .OrderByDescending(d => d.StartDate)
            .Select(d => new
            {
                d.Id, d.ToManagerEmployeeId, d.StartDate, d.EndDate, d.Reason, d.CreatedAt,
                ToName = d.ToManager == null ? null : (d.ToManager.FirstNameEn + " " + d.ToManager.LastNameEn)
            })
            .ToListAsync();
        return Ok(rows);
    }

    /// <summary>Active delegations FOR the current user — others have given them approval power.</summary>
    [HttpGet("active-for-me")]
    public async Task<IActionResult> ActiveForMe()
    {
        var toId = await User.GetEmployeeIdAsync(db);
        if (toId == null) return Forbid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var rows = await db.LeaveDelegations
            .AsNoTracking()
            .Include(d => d.FromManager)
            .Where(d => d.ToManagerEmployeeId == toId.Value
                && d.StartDate <= today && d.EndDate >= today)
            .Select(d => new
            {
                d.Id, d.FromManagerEmployeeId, d.StartDate, d.EndDate,
                FromName = d.FromManager == null ? null : (d.FromManager.FirstNameEn + " " + d.FromManager.LastNameEn)
            })
            .ToListAsync();
        return Ok(rows);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateRequest req)
    {
        var fromId = await User.GetEmployeeIdAsync(db);
        if (fromId == null) return Forbid();
        if (req.EndDate < req.StartDate) return BadRequest(new { error = "InvalidDateRange" });
        if (req.ToManagerEmployeeId == fromId.Value) return BadRequest(new { error = "CannotDelegateToSelf" });

        var del = new LeaveDelegation
        {
            FromManagerEmployeeId = fromId.Value,
            ToManagerEmployeeId = req.ToManagerEmployeeId,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            Reason = req.Reason,
        };
        db.LeaveDelegations.Add(del);
        await db.SaveChangesAsync();
        return Created($"/api/v1/leave-delegations/{del.Id}", new { del.Id });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancel(Guid id)
    {
        var fromId = await User.GetEmployeeIdAsync(db);
        if (fromId == null) return Forbid();
        var del = await db.LeaveDelegations.FirstOrDefaultAsync(d => d.Id == id && d.FromManagerEmployeeId == fromId.Value);
        if (del == null) return NotFound();
        db.LeaveDelegations.Remove(del);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
