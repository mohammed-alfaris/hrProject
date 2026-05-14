using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// Mobile clients register their FCM/APNs push tokens here so a future push sender can target them.
/// Tokens are upserted: re-registering the same token bumps LastSeenAt rather than creating duplicates.
/// </summary>
[ApiController]
[Route("api/v1/me/device-tokens")]
[Authorize]
public class DeviceTokensController(PulseHrDbContext db) : ControllerBase
{
    public record RegisterRequest(string Token, string Platform, string? DeviceModel);

    private Guid? UserId()
    {
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(uid, out var p) ? p : null;
    }

    [HttpPost]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req)
    {
        var userId = UserId();
        if (userId == null) return Forbid();
        if (string.IsNullOrEmpty(req.Token) || string.IsNullOrEmpty(req.Platform))
            return BadRequest(new { error = "MissingTokenOrPlatform" });

        // 1. Upsert into the multi-device table.
        var existing = await db.DevicePushTokens.FirstOrDefaultAsync(t => t.Token == req.Token);
        if (existing != null)
        {
            existing.UserId = userId.Value;
            existing.Platform = req.Platform;
            existing.DeviceModel = req.DeviceModel;
            existing.LastSeenAt = DateTimeOffset.UtcNow;
        }
        else
        {
            db.DevicePushTokens.Add(new DevicePushToken
            {
                UserId = userId.Value,
                Token = req.Token,
                Platform = req.Platform,
                DeviceModel = req.DeviceModel,
                LastSeenAt = DateTimeOffset.UtcNow,
            });
        }

        // 2. Mirror onto AppUser so a single SELECT yields the user's current
        // token. Treated as the "latest" — overwritten on every call.
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId.Value);
        if (user != null)
        {
            user.FcmToken = req.Token;
            user.FcmPlatform = req.Platform;
            user.FcmTokenUpdatedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete]
    public async Task<IActionResult> Unregister([FromQuery] string token)
    {
        var userId = UserId();
        if (userId == null) return Forbid();
        await db.DevicePushTokens
            .Where(t => t.Token == token && t.UserId == userId.Value)
            .ExecuteDeleteAsync();
        // Clear the AppUser mirror if it matches.
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId.Value && u.FcmToken == token);
        if (user != null)
        {
            user.FcmToken = null;
            user.FcmPlatform = null;
            user.FcmTokenUpdatedAt = null;
            await db.SaveChangesAsync();
        }
        return NoContent();
    }
}
