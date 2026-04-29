using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using PulseHr.Api.Resources;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Auth;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

/// <summary>
/// Admin-only management of app_users (the login accounts). Separate from EmployeesController
/// because not every AppUser is linked to an Employee (e.g. system / integration accounts).
/// </summary>
[ApiController]
[Route("api/v1/users")]
// Class-level: SuperAdmin / HRAdmin / ReadOnlyAdmin can hit this controller. Mutation methods
// re-narrow to SuperAdmin/HRAdmin via method-level [Authorize] (combined as logical AND).
[Authorize(Roles = "SuperAdmin,HRAdmin,ReadOnlyAdmin")]
public class UsersController(
    PulseHrDbContext db,
    IOptions<AuthOptions> authOpts,
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    public record CreateUserRequest(string Username, string Email, string Password, string Role, Guid? EmployeeId);
    public record UpdateUserRequest(string Email, string Role, bool IsActive, Guid? EmployeeId);
    public record ResetPasswordAdminRequest(string NewPassword);

    private static readonly string[] AllowedRoles = { "SuperAdmin", "HRAdmin", "Manager", "Employee", "ReadOnlyAdmin" };
    private const string MutationRoles = "SuperAdmin,HRAdmin";

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? q, [FromQuery] string? role, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        var query = db.AppUsers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(q))
            query = query.Where(u => u.Username.Contains(q) || u.Email.Contains(q));
        if (!string.IsNullOrEmpty(role))
            query = query.Where(u => u.Role == role);

        var total = await query.CountAsync();
        var rows = await query
            .OrderBy(u => u.Username)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                u.Id,
                u.Username,
                u.Email,
                u.Role,
                u.IsActive,
                u.LastLoginAt,
                u.LockedUntil,
                u.FailedLoginAttempts,
                u.EmployeeId,
                EmployeeName = u.Employee == null ? null
                    : (u.Employee.FirstNameEn + " " + u.Employee.LastNameEn)
            })
            .ToListAsync();
        return Ok(new { total, page, pageSize, items = rows });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var user = await db.AppUsers
            .AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new
            {
                u.Id, u.Username, u.Email, u.Role, u.IsActive, u.EmployeeId,
                u.LastLoginAt, u.LockedUntil, u.FailedLoginAttempts
            })
            .FirstOrDefaultAsync();
        if (user == null) return NotFound();
        return Ok(user);
    }

    [HttpPost]
    [Authorize(Roles = MutationRoles)]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest req)
    {
        if (!AllowedRoles.Contains(req.Role)) return BadRequest(new { error = "InvalidRole" });
        if (await db.AppUsers.AnyAsync(u => u.Username == req.Username))
            return Conflict(new { error = loc["UsernameExists"].Value });
        if (await db.AppUsers.AnyAsync(u => u.Email == req.Email))
            return Conflict(new { error = loc["EmailExists"].Value });
        if (!PasswordPolicy.Validate(req.Password, authOpts.Value, out var policyError))
            return BadRequest(new { error = policyError });

        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            Username = req.Username.Trim(),
            Email = req.Email.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            Role = req.Role,
            IsActive = true,
            EmployeeId = req.EmployeeId,
        };
        db.AppUsers.Add(user);
        await db.SaveChangesAsync();
        return Created($"/api/v1/users/{user.Id}", new { user.Id });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = MutationRoles)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateUserRequest req)
    {
        if (!AllowedRoles.Contains(req.Role)) return BadRequest(new { error = "InvalidRole" });
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null) return NotFound();

        if (await db.AppUsers.AnyAsync(u => u.Email == req.Email && u.Id != id))
            return Conflict(new { error = loc["EmailExists"].Value });

        user.Email = req.Email.Trim();
        user.Role = req.Role;
        user.IsActive = req.IsActive;
        user.EmployeeId = req.EmployeeId;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Admin force-resets another user's password (e.g. they forgot it and asked HR).</summary>
    [HttpPost("{id:guid}/reset-password")]
    [Authorize(Roles = MutationRoles)]
    public async Task<IActionResult> ResetPassword(Guid id, [FromBody] ResetPasswordAdminRequest req)
    {
        if (!PasswordPolicy.Validate(req.NewPassword, authOpts.Value, out var policyError))
            return BadRequest(new { error = policyError });
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null) return NotFound();
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);
        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        await db.RefreshTokens
            .Where(r => r.UserId == id && r.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:guid}/unlock")]
    [Authorize(Roles = MutationRoles)]
    public async Task<IActionResult> Unlock(Guid id)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null) return NotFound();
        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Soft-deactivate (preserves audit trail). Hard delete is intentionally not exposed.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = MutationRoles)]
    public async Task<IActionResult> Deactivate(Guid id)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null) return NotFound();
        user.IsActive = false;
        await db.RefreshTokens
            .Where(r => r.UserId == id && r.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Recent login audits — defaults to last 100 entries.</summary>
    [HttpGet("audits")]
    public async Task<IActionResult> Audits([FromQuery] Guid? userId, [FromQuery] int limit = 100)
    {
        limit = Math.Clamp(limit, 1, 500);
        var query = db.LoginAudits.AsNoTracking().AsQueryable();
        if (userId.HasValue) query = query.Where(a => a.UserId == userId.Value);
        var rows = await query
            .OrderByDescending(a => a.At)
            .Take(limit)
            .Select(a => new { a.Id, a.UserId, a.Username, a.Success, a.FailureReason, a.IpAddress, a.UserAgent, a.At })
            .ToListAsync();
        return Ok(rows);
    }
}
