using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Middleware;

public static class UserExtensions
{
    /// <summary>
    /// Resolves the EmployeeId linked to the current JWT user. Returns null if the user has no
    /// AppUser record or no linked employee (e.g. an admin without a profile). Callers should
    /// 403 / Forbid when null.
    /// </summary>
    public static async Task<Guid?> GetEmployeeIdAsync(this ClaimsPrincipal principal, PulseHrDbContext db)
    {
        var sub = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out var userId)) return null;
        var user = await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        return user?.EmployeeId;
    }
}
