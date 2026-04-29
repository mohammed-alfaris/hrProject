using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/notifications")]
[Authorize]
public class NotificationsController(PulseHrDbContext db) : ControllerBase
{
    private Guid? CurrentUserId()
    {
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(uid, out var p) ? p : null;
    }

    private string? CurrentRole() => User.FindFirstValue(ClaimTypes.Role);

    /// <summary>Returns the 50 most recent unread notifications targeted at the current user OR their role.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] bool unreadOnly = false)
    {
        var userId = CurrentUserId();
        var role = CurrentRole();
        if (userId == null) return Forbid();

        var q = db.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId.Value || (n.UserId == null && n.Role == role));
        if (unreadOnly) q = q.Where(n => !n.IsRead);
        var rows = await q.OrderByDescending(n => n.CreatedAt).Take(50).ToListAsync();
        return Ok(rows);
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> UnreadCount()
    {
        var userId = CurrentUserId();
        var role = CurrentRole();
        if (userId == null) return Forbid();
        var c = await db.Notifications
            .CountAsync(n => !n.IsRead && (n.UserId == userId.Value || (n.UserId == null && n.Role == role)));
        return Ok(new { count = c });
    }

    [HttpPut("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id)
    {
        var userId = CurrentUserId();
        if (userId == null) return Forbid();
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id);
        if (n == null) return NotFound();
        if (n.UserId != userId.Value) return Forbid();
        n.IsRead = true;
        n.ReadAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllRead()
    {
        var userId = CurrentUserId();
        if (userId == null) return Forbid();
        await db.Notifications
            .Where(n => n.UserId == userId.Value && !n.IsRead)
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAt, DateTimeOffset.UtcNow));
        return NoContent();
    }
}
