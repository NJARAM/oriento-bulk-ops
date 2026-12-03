using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Controllers;

/// <summary>Sign-in, sign-out, the current user, and changing one's own password.</summary>
[Route("api/auth")]
public class AuthController(AppDbContext db, IPasswordHasher<AppUser> hasher) : ApiControllerBase
{
    private const string BadLogin = "Wrong username or password.";
    private const int MaxFailures = 5;

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<MeDto> Login(LoginRequest r, CancellationToken ct)
    {
        var name = r.Username.Trim().ToLowerInvariant();
        var u = await db.Users.Include(x => x.Client).SingleOrDefaultAsync(x => x.Username == name, ct);
        if (u is null)
        {
            // Spend the same time as a real check so usernames cannot be probed by timing.
            hasher.VerifyHashedPassword(new AppUser(), DummyHash, r.Password);
            throw new DomainException(BadLogin, StatusCodes.Status401Unauthorized);
        }
        var now = DateTimeOffset.UtcNow;
        if (u.LockedUntil > now)
            throw new DomainException($"Too many wrong passwords. Try again after {u.LockedUntil.Value.ToOffset(TimeSpan.FromHours(3)):HH:mm}.", StatusCodes.Status429TooManyRequests);

        var result = hasher.VerifyHashedPassword(u, u.PasswordHash, r.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            // Lock the account for 5 minutes after every 5 consecutive failures.
            u.FailedLogins++;
            if (u.FailedLogins % MaxFailures == 0) u.LockedUntil = now.AddMinutes(5);
            await db.SaveChangesAsync(ct);
            throw new DomainException(BadLogin, StatusCodes.Status401Unauthorized);
        }
        if (!u.IsActive) throw new DomainException(BadLogin, StatusCodes.Status401Unauthorized);
        if (result == PasswordVerificationResult.SuccessRehashNeeded) u.PasswordHash = hasher.HashPassword(u, r.Password);

        u.FailedLogins = 0;
        u.LockedUntil = null;
        u.LastLoginAt = now;
        await db.SaveChangesAsync(ct);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthClaims.Principal(u));
        return ToMe(u);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<MeDto> Me(CancellationToken ct) => ToMe(await LoadSelfAsync(ct));

    [HttpPost("change-password")]
    [Authorize]
    public async Task<MeDto> ChangePassword(ChangePasswordRequest r, CancellationToken ct)
    {
        var u = await LoadSelfAsync(ct);
        if (hasher.VerifyHashedPassword(u, u.PasswordHash, r.CurrentPassword) == PasswordVerificationResult.Failed)
            throw new DomainException("Your current password is not correct.");
        if (r.NewPassword == r.CurrentPassword) throw new DomainException("Choose a password different from the current one.");
        PasswordPolicy.Validate(r.NewPassword, u.Username);

        u.PasswordHash = hasher.HashPassword(u, r.NewPassword);
        u.MustChangePassword = false;
        u.SecurityStamp++; // ends this user's other sessions
        await db.SaveChangesAsync(ct);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthClaims.Principal(u));
        return ToMe(u);
    }

    private async Task<AppUser> LoadSelfAsync(CancellationToken ct)
    {
        var id = User.UserId();
        return await db.Users.Include(x => x.Client).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new DomainException("Session expired.", StatusCodes.Status401Unauthorized);
    }

    private static MeDto ToMe(AppUser u) =>
        new(u.Id, u.Username, u.DisplayName, u.Role, u.ClientId, u.Client?.Name, u.MustChangePassword, Permissions.For(u.Role));

    private static readonly string DummyHash = new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString());
}

public static class PasswordPolicy
{
    public const int MinLength = 10;

    public static void Validate(string password, string username)
    {
        if (password.Length < MinLength) throw new DomainException($"Passwords must be at least {MinLength} characters.");
        if (password.Contains(username, StringComparison.OrdinalIgnoreCase)) throw new DomainException("The password must not contain the username.");
        if (password.Distinct().Count() < 4) throw new DomainException("The password is too simple.");
    }
}
