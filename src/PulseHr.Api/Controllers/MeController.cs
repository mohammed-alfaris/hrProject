using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// Per-user preferences that the client owns (locale right now; theme, timezone
/// later). Distinct from /api/v1/employees/me which exposes the HR-side profile.
/// </summary>
[ApiController]
[Route("api/v1/me")]
[Authorize]
public class MeController(PulseHrDbContext db) : ControllerBase
{
    public record LocaleRequest(string Locale);

    /// <summary>
    /// Updates the caller's preferred UI locale ("ar" or "en"). The server uses
    /// this when picking the title/body language for FCM push notifications so
    /// the OS-level banner matches what the user sees in the app.
    /// </summary>
    [HttpPut("locale")]
    public async Task<IActionResult> SetLocale([FromBody] LocaleRequest req)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var normalized = (req.Locale ?? "").Trim().ToLowerInvariant();
        if (normalized != "ar" && normalized != "en")
            return BadRequest(new { error = "InvalidLocale" });

        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null) return NotFound();
        user.Locale = normalized;
        await db.SaveChangesAsync();
        return NoContent();
    }
}
