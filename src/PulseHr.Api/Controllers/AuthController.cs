using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using PulseHr.Api.Resources;
using PulseHr.Domain.Entities;
using PulseHr.Infrastructure.Auth;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

public class AuthOptions
{
    public int MaxFailedAttempts { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
    public int PasswordMinLength { get; set; } = 8;
}

[ApiController]
[Route("api/v1/auth")]
[EnableRateLimiting("login")]
public class AuthController(
    PulseHrDbContext db,
    JwtService jwt,
    IOptions<AuthOptions> authOpts,
    IStringLocalizer<SharedResources> loc) : ControllerBase
{
    public record LoginRequest(string Username, string Password);
    public record RefreshRequest(string RefreshToken);
    public record ForgotPasswordRequest(string Username);
    public record ResetPasswordRequest(string Token, string NewPassword);
    public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

    private string ClientIp() =>
        Request.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private string ClientUserAgent() =>
        Request.Headers.UserAgent.ToString();

    private async Task LogAttempt(Guid? userId, string username, bool success, string? failureReason)
    {
        db.LoginAudits.Add(new LoginAudit
        {
            UserId = userId,
            Username = username,
            Success = success,
            FailureReason = failureReason,
            IpAddress = ClientIp(),
            UserAgent = ClientUserAgent(),
            At = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var opts = authOpts.Value;
        var user = await db.AppUsers
            .FirstOrDefaultAsync(u => u.Username == req.Username);

        if (user == null)
        {
            await LogAttempt(null, req.Username, false, "UnknownUser");
            return Unauthorized(new { error = loc["InvalidCredentials"].Value });
        }

        if (!user.IsActive)
        {
            await LogAttempt(user.Id, user.Username, false, "InactiveUser");
            return Unauthorized(new { error = loc["InvalidCredentials"].Value });
        }

        if (user.LockedUntil.HasValue && user.LockedUntil.Value > DateTimeOffset.UtcNow)
        {
            await LogAttempt(user.Id, user.Username, false, "Locked");
            return StatusCode(423, new
            {
                error = loc["AccountLocked"].Value,
                lockedUntil = user.LockedUntil.Value
            });
        }

        if (!BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= opts.MaxFailedAttempts)
            {
                user.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(opts.LockoutMinutes);
                user.FailedLoginAttempts = 0;   // reset counter; the lock is the consequence
            }
            await db.SaveChangesAsync();
            await LogAttempt(user.Id, user.Username, false, "BadPassword");
            return Unauthorized(new { error = loc["InvalidCredentials"].Value });
        }

        // Success — reset counter, clear any prior lock, stamp last login
        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        user.LastLoginAt = DateTimeOffset.UtcNow;

        var (refreshPlain, refreshEntity) = jwt.GenerateRefreshToken(user.Id);
        db.RefreshTokens.Add(refreshEntity);
        await db.SaveChangesAsync();
        await LogAttempt(user.Id, user.Username, true, null);

        return Ok(new
        {
            accessToken = jwt.GenerateAccessToken(user),
            refreshToken = refreshPlain,
            user = new { user.Id, user.Username, user.Email, user.Role, user.EmployeeId }
        });
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest req)
    {
        if (string.IsNullOrEmpty(req.RefreshToken))
            return Unauthorized(new { error = loc["InvalidRefreshToken"].Value });

        var hash = JwtService.HashToken(req.RefreshToken);
        var token = await db.RefreshTokens
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.TokenHash == hash);

        if (token == null || !token.IsActive || token.User == null || !token.User.IsActive)
            return Unauthorized(new { error = loc["InvalidRefreshToken"].Value });

        // Rotate: revoke old, mint a new one
        token.RevokedAt = DateTimeOffset.UtcNow;
        var (newPlain, newEntity) = jwt.GenerateRefreshToken(token.UserId);
        db.RefreshTokens.Add(newEntity);
        await db.SaveChangesAsync();

        return Ok(new
        {
            accessToken = jwt.GenerateAccessToken(token.User),
            refreshToken = newPlain
        });
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest req)
    {
        if (string.IsNullOrEmpty(req.RefreshToken)) return NoContent();
        var hash = JwtService.HashToken(req.RefreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash);
        if (token != null)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        return NoContent();
    }

    /// <summary>
    /// Issues a one-time, single-use password reset token (SHA-256 hashed).
    /// The plaintext is returned in the response in dev; in prod it would be emailed and not exposed.
    /// </summary>
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest req)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Username == req.Username && u.IsActive);
        if (user == null) return Ok(new { sent = true });   // don't leak whether the user exists

        var plain = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        user.PasswordResetTokenHash = JwtService.HashToken(plain);
        user.PasswordResetExpiresAt = DateTimeOffset.UtcNow.AddHours(1);
        await db.SaveChangesAsync();

        // TODO Phase 9: hand the plaintext off to the email sender. For now, surface in dev so QA can test.
        var devEnv = HttpContext.RequestServices.GetService<IWebHostEnvironment>();
        var devToken = devEnv?.IsDevelopment() == true ? plain : null;
        return Ok(new { sent = true, devToken });
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest req)
    {
        var hash = JwtService.HashToken(req.Token);
        var user = await db.AppUsers
            .FirstOrDefaultAsync(u => u.PasswordResetTokenHash == hash && u.IsActive);

        if (user == null
            || user.PasswordResetExpiresAt == null
            || user.PasswordResetExpiresAt.Value < DateTimeOffset.UtcNow)
            return BadRequest(new { error = loc["InvalidResetToken"].Value });

        if (!PasswordPolicy.Validate(req.NewPassword, authOpts.Value, out var policyError))
            return BadRequest(new { error = policyError });

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);
        user.PasswordResetTokenHash = null;
        user.PasswordResetExpiresAt = null;
        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        // Revoke all active refresh tokens — passwords change → kick all sessions
        await db.RefreshTokens
            .Where(r => r.UserId == user.Id && r.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
    {
        var userId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null) return Unauthorized();

        if (!BCrypt.Net.BCrypt.Verify(req.CurrentPassword, user.PasswordHash))
            return BadRequest(new { error = loc["WrongCurrentPassword"].Value });

        if (!PasswordPolicy.Validate(req.NewPassword, authOpts.Value, out var policyError))
            return BadRequest(new { error = policyError });

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);
        await db.SaveChangesAsync();
        return NoContent();
    }
}

internal static class PasswordPolicy
{
    public static bool Validate(string password, AuthOptions opts, out string error)
    {
        if (string.IsNullOrEmpty(password) || password.Length < opts.PasswordMinLength)
        {
            error = $"PasswordTooShort:{opts.PasswordMinLength}";
            return false;
        }
        if (!password.Any(char.IsUpper)) { error = "PasswordNeedsUppercase"; return false; }
        if (!password.Any(char.IsLower)) { error = "PasswordNeedsLowercase"; return false; }
        if (!password.Any(char.IsDigit)) { error = "PasswordNeedsDigit"; return false; }
        error = "";
        return true;
    }
}
