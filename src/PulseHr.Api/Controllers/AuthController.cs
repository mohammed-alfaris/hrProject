using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using PulseHr.Api.Resources;
using PulseHr.Infrastructure.Auth;
using PulseHr.Infrastructure.Persistence;

namespace PulseHr.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController(PulseHrDbContext db, JwtService jwt, IStringLocalizer<SharedResources> loc) : ControllerBase
{
    public record LoginRequest(string Username, string Password);
    public record RefreshRequest(string RefreshToken);

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var user = await db.AppUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == req.Username && u.IsActive);

        if (user == null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            return Unauthorized(new { error = loc["InvalidCredentials"].Value });

        // Update LastLoginAt directly — avoids change-tracker concurrency issues
        await db.AppUsers
            .Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastLoginAt, DateTimeOffset.UtcNow));

        var refresh = jwt.GenerateRefreshToken(user.Id);
        db.RefreshTokens.Add(refresh);
        await db.SaveChangesAsync();

        return Ok(new
        {
            accessToken = jwt.GenerateAccessToken(user),
            refreshToken = refresh.Token,
            user = new { user.Id, user.Username, user.Email, user.Role, user.EmployeeId }
        });
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest req)
    {
        var token = await db.RefreshTokens
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.Token == req.RefreshToken);

        if (token == null || !token.IsActive || token.User == null)
            return Unauthorized(new { error = loc["InvalidRefreshToken"].Value });

        token.RevokedAt = DateTimeOffset.UtcNow;
        var newRefresh = jwt.GenerateRefreshToken(token.UserId);
        token.User.RefreshTokens.Add(newRefresh);
        await db.SaveChangesAsync();

        return Ok(new
        {
            accessToken = jwt.GenerateAccessToken(token.User),
            refreshToken = newRefresh.Token
        });
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] RefreshRequest req)
    {
        var token = await db.RefreshTokens.FirstOrDefaultAsync(r => r.Token == req.RefreshToken);
        if (token != null)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        }
        return NoContent();
    }
}
