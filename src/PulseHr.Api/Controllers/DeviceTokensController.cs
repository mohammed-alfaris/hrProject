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
    private static readonly HashSet<string> AllowedPlatforms =
        new(StringComparer.OrdinalIgnoreCase) { "ios", "android", "web" };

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
        if (string.IsNullOrWhiteSpace(req.Token) || string.IsNullOrWhiteSpace(req.Platform))
            return BadRequest(new { error = "MissingTokenOrPlatform" });
        if (!AllowedPlatforms.Contains(req.Platform))
            return BadRequest(new { error = "InvalidPlatform" });
        // FCM tokens are typically ~163 chars; APNs device tokens up to ~200. Reject obvious junk.
        if (req.Token.Length > 1024)
            return BadRequest(new { error = "TokenTooLong" });

        var platform = req.Platform.ToLowerInvariant();

        // 1. Upsert into the multi-device table.
        // SECURITY: if a row with this token already exists under a *different* user,
        // delete it before re-creating under the caller. This handles the legitimate
        // case where a device is re-provisioned to a new user (FCM token rolls over
        // very rarely) while preventing silent ownership transfer.
        var existing = await db.DevicePushTokens.FirstOrDefaultAsync(t => t.Token == req.Token);
        if (existing != null)
        {
            if (existing.UserId != userId.Value)
            {
                db.DevicePushTokens.Remove(existing);
                db.DevicePushTokens.Add(new DevicePushToken
                {
                    UserId = userId.Value,
                    Token = req.Token,
                    Platform = platform,
                    DeviceModel = req.DeviceModel,
                    LastSeenAt = DateTimeOffset.UtcNow,
                });
            }
            else
            {
                existing.Platform = platform;
                existing.DeviceModel = req.DeviceModel;
                existing.LastSeenAt = DateTimeOffset.UtcNow;
            }
        }
        else
        {
            db.DevicePushTokens.Add(new DevicePushToken
            {
                UserId = userId.Value,
                Token = req.Token,
                Platform = platform,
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
            user.FcmPlatform = platform;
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
