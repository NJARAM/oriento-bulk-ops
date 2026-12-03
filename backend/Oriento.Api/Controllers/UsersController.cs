using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Dtos;

namespace Oriento.Api.Controllers;

/// <summary>User accounts and roles. Administrators only.</summary>
[Route("api/users")]
[Authorize(Policy = Permissions.ManageUsers)]
public class UsersController(AppDbContext db, IPasswordHasher<AppUser> hasher) : ApiControllerBase
{
    [HttpGet]
    public async Task<List<UserDto>> List(CancellationToken ct) =>
        (await db.Users.AsNoTracking().Include(u => u.Client).OrderBy(u => u.Role).ThenBy(u => u.Username).ToListAsync(ct)).Select(ToDto).ToList();

    /// <summary>Roles with the permissions each one holds, for the role picker.</summary>
    [HttpGet("roles")]
    public List<RoleInfoDto> Roles() =>
        Enum.GetValues<UserRole>().Select(r => new RoleInfoDto(r, Label(r), Permissions.For(r))).ToList();

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(CreateUserRequest r, CancellationToken ct)
    {
        var name = r.Username.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Username == name, ct)) throw DomainException.Conflict($"Username {name} is already taken.");
        var client = await ValidateClientAsync(r.Role, r.ClientId, ct);
        PasswordPolicy.Validate(r.Password, name);

        var u = new AppUser
        {
            Username = name, DisplayName = r.DisplayName.Trim(), Role = r.Role, ClientId = client?.Id, Client = client,
            MustChangePassword = true // the admin knows this password; the user sets their own at first sign-in
        };
        u.PasswordHash = hasher.HashPassword(u, r.Password);
        db.Users.Add(u);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(List), ToDto(u));
    }

    [HttpPut("{id:int}")]
    public async Task<UserDto> Update(int id, UpdateUserRequest r, CancellationToken ct)
    {
        var u = await db.Users.Include(x => x.Client).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw DomainException.NotFound("User");
        var self = id == User.UserId();
        if (self && (!r.IsActive || r.Role != UserRole.Admin))
            throw DomainException.Conflict("You cannot deactivate yourself or remove your own administrator role.");
        if (u.Role == UserRole.Admin && u.IsActive && (r.Role != UserRole.Admin || !r.IsActive)
            && !await db.Users.AnyAsync(x => x.Id != id && x.Role == UserRole.Admin && x.IsActive, ct))
            throw DomainException.Conflict("At least one active administrator must remain.");

        var client = await ValidateClientAsync(r.Role, r.ClientId, ct);
        if (u.IsActive && !r.IsActive) u.SecurityStamp++; // sign the user out everywhere
        u.DisplayName = r.DisplayName.Trim();
        u.Role = r.Role;
        u.ClientId = client?.Id;
        u.Client = client;
        u.IsActive = r.IsActive;
        await db.SaveChangesAsync(ct);
        return ToDto(u);
    }

    /// <summary>Sets a temporary password, ends the user's sessions, and makes them choose a new one at sign-in.</summary>
    [HttpPost("{id:int}/reset-password")]
    public async Task<UserDto> ResetPassword(int id, ResetPasswordRequest r, CancellationToken ct)
    {
        var u = await db.Users.Include(x => x.Client).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw DomainException.NotFound("User");
        if (id == User.UserId()) throw new DomainException("Use Change password for your own account.");
        PasswordPolicy.Validate(r.NewPassword, u.Username);
        u.PasswordHash = hasher.HashPassword(u, r.NewPassword);
        u.MustChangePassword = true;
        u.SecurityStamp++;
        u.FailedLogins = 0;   // a reset also unlocks the account
        u.LockedUntil = null;
        await db.SaveChangesAsync(ct);
        return ToDto(u);
    }

    private async Task<Client?> ValidateClientAsync(UserRole role, int? clientId, CancellationToken ct)
    {
        if (role != UserRole.Client) return null;
        if (clientId is null) throw new DomainException("Client users must be linked to a client.");
        return await db.Clients.SingleOrDefaultAsync(c => c.Id == clientId, ct) ?? throw new DomainException("Choose a client from the client list.");
    }

    private static UserDto ToDto(AppUser u) =>
        new(u.Id, u.Username, u.DisplayName, u.Role, u.ClientId, u.Client?.Name, u.IsActive, u.MustChangePassword, u.CreatedAt, u.LastLoginAt);

    public static string Label(UserRole r) => r switch
    {
        UserRole.Admin => "Administrator",
        UserRole.OperationsManager => "Operations manager",
        UserRole.DocumentationOfficer => "Documentation officer",
        UserRole.StoresClerk => "Stores clerk",
        UserRole.DispatchClerk => "Dispatch clerk",
        UserRole.Supervisor => "Supervisor",
        UserRole.FinanceOfficer => "Finance officer",
        UserRole.Client => "Client (portal)",
        _ => r.ToString()
    };
}
