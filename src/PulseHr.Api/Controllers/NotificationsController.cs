using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Application.Notifications;
using PulseHr.Domain.Entities;
using PulseHr.Domain.Enums;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/notifications")]
[Authorize]
public class NotificationsController(
    PulseHrDbContext db,
    INotificationService notify) : ControllerBase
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

    public record BroadcastRequest(
        string TitleAr, string TitleEn,
        string? BodyAr, string? BodyEn,
        string? ImageUrl,
        Guid[]? EmployeeIds);     // null OR empty array → send to ALL Active employees

    /// <summary>Admin tool: send a custom notification to a chosen set of
    /// employees (or all). Each recipient gets one Notification row, one push,
    /// and an entry in the mobile inbox. Title/body are stored bilingually;
    /// the receiver sees the locale they're currently using.</summary>
    [HttpPost("broadcast")]
    [Authorize(Roles = "SuperAdmin,HRAdmin")]
    public async Task<IActionResult> Broadcast([FromBody] BroadcastRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.TitleAr) && string.IsNullOrWhiteSpace(req.TitleEn))
            return BadRequest(new { error = "TitleRequired" });

        // Resolve recipient AppUser IDs from the picked employee IDs (or all Active).
        var employeeQuery = db.Employees.Where(e => e.Status == EmployeeStatus.Active);
        if (req.EmployeeIds is { Length: > 0 })
            employeeQuery = employeeQuery.Where(e => req.EmployeeIds.Contains(e.Id));

        var pickedEmpIds = await employeeQuery.Select(e => e.Id).ToListAsync();
        if (pickedEmpIds.Count == 0)
            return BadRequest(new { error = "NoRecipients" });

        var userIds = await db.AppUsers
            .Where(u => u.EmployeeId != null && pickedEmpIds.Contains(u.EmployeeId.Value))
            .Select(u => u.Id)
            .ToListAsync();

        var sent = 0;
        foreach (var uid in userIds)
        {
            await notify.NotifyAsync(new NotificationPayload
            {
                UserId = uid,
                Kind = NotificationKind.Other,
                TitleAr = string.IsNullOrWhiteSpace(req.TitleAr) ? req.TitleEn : req.TitleAr,
                TitleEn = string.IsNullOrWhiteSpace(req.TitleEn) ? req.TitleAr : req.TitleEn,
                BodyAr = req.BodyAr,
                BodyEn = req.BodyEn,
                ImageUrl = string.IsNullOrWhiteSpace(req.ImageUrl) ? null : req.ImageUrl,
                Url = "/notifications",
            });
            sent++;
        }

        return Ok(new { recipients = userIds.Count, employees = pickedEmpIds.Count, sent });
    }
}
