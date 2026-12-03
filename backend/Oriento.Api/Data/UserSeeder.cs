using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Domain;

namespace Oriento.Api.Data;

/// <summary>
/// Creates the first users when the Users table is empty.
/// With sample data on, one demo user per role is created with <c>Seed:DemoPassword</c>.
/// Otherwise a single <c>admin</c> is created from <c>Auth:BootstrapAdminPassword</c> and must change it at first sign-in.
/// </summary>
public static class UserSeeder
{
    public static async Task EnsureAsync(AppDbContext db, IConfiguration config, IPasswordHasher<AppUser> hasher, ILogger log, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct)) return;

        if (config.GetValue("Seed:SampleData", true))
        {
            var pwd = config["Seed:DemoPassword"];
            if (string.IsNullOrWhiteSpace(pwd)) { log.LogError("Seed:DemoPassword is not set; no users created."); return; }
            (string User, string Name, UserRole Role, string? Client)[] demo =
            [
                ("admin", "System Administrator", UserRole.Admin, null),
                ("manager", "Operations Manager", UserRole.OperationsManager, null),
                ("docs", "Documentation Officer", UserRole.DocumentationOfficer, null),
                ("stores", "Stores Clerk", UserRole.StoresClerk, null),
                ("dispatch", "Dispatch Clerk", UserRole.DispatchClerk, null),
                ("supervisor", "Yard Supervisor", UserRole.Supervisor, null),
                ("finance", "Finance Officer", UserRole.FinanceOfficer, null),
                ("client.a", "Client A (portal)", UserRole.Client, "Client A"),
                ("client.b", "Client B (portal)", UserRole.Client, "Client B"),
            ];
            var clients = await db.Clients.ToDictionaryAsync(c => c.Name, ct);
            foreach (var d in demo)
            {
                if (d.Client is not null && !clients.ContainsKey(d.Client)) continue; // sample client missing: skip its portal user
                db.Users.Add(Make(hasher, d.User, d.Name, d.Role, d.Client is null ? null : clients[d.Client].Id, pwd, mustChange: false));
            }
            log.LogInformation("Created {Count} demo users (password from Seed:DemoPassword).", demo.Length);
        }
        else
        {
            var pwd = config["Auth:BootstrapAdminPassword"];
            if (string.IsNullOrWhiteSpace(pwd)) { log.LogError("No users exist and Auth:BootstrapAdminPassword is not set. Set it to create the first admin."); return; }
            db.Users.Add(Make(hasher, "admin", "System Administrator", UserRole.Admin, null, pwd, mustChange: true));
            log.LogInformation("Created bootstrap user 'admin'; the password must be changed at first sign-in.");
        }
        await db.SaveChangesAsync(ct);
    }

    private static AppUser Make(IPasswordHasher<AppUser> hasher, string username, string name, UserRole role, int? clientId, string password, bool mustChange)
    {
        var u = new AppUser { Username = username, DisplayName = name, Role = role, ClientId = clientId, MustChangePassword = mustChange };
        u.PasswordHash = hasher.HashPassword(u, password);
        return u;
    }
}
