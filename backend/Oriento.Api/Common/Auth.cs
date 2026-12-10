using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using static Oriento.Api.Domain.UserRole;

namespace Oriento.Api.Common;

/// <summary>
/// Named permissions (authorization policies) and the roles that hold them. This table is the single
/// source of truth: controllers use the policy names, and <c>/api/auth/me</c> sends the caller's
/// permissions to the web app so it can hide what the user may not do.
/// </summary>
public static class Permissions
{
    public const string Staff = "Staff";
    public const string ManageFiles = "ManageFiles";
    public const string ConfirmInbound = "ConfirmInbound";
    public const string ConfirmOutbound = "ConfirmOutbound";
    public const string SimulateTickets = "SimulateTickets";
    public const string ApproveVariance = "ApproveVariance";
    public const string PostBagging = "PostBagging";
    public const string CloseBagging = "CloseBagging";
    public const string ApproveBagging = "ApproveBagging";
    public const string ApproveInvoices = "ApproveInvoices";
    public const string ManageBilling = "ManageBilling";
    public const string ManageCosts = "ManageCosts";
    public const string ManageTariffs = "ManageTariffs";
    public const string ManageUsers = "ManageUsers";
    public const string ManageMasterData = "ManageMasterData";
    public const string ManageSettings = "ManageSettings";
    public const string ViewPortal = "ViewPortal";

    private static readonly UserRole[] AllStaff = [Admin, OperationsManager, DocumentationOfficer, StoresClerk, DispatchClerk, Supervisor, FinanceOfficer];

    public static readonly IReadOnlyDictionary<string, UserRole[]> Map = new Dictionary<string, UserRole[]>
    {
        [Staff] = AllStaff,
        [ManageFiles] = [Admin, OperationsManager, DocumentationOfficer],
        [ConfirmInbound] = [Admin, OperationsManager, Supervisor, StoresClerk],
        [ConfirmOutbound] = [Admin, OperationsManager, Supervisor, DispatchClerk],
        [SimulateTickets] = [Admin, OperationsManager, Supervisor],
        [ApproveVariance] = [Admin, OperationsManager, Supervisor],
        [PostBagging] = [Admin, OperationsManager, Supervisor, StoresClerk],
        [CloseBagging] = [Admin, OperationsManager, Supervisor],
        // Maker-checker: the approver must also be a different user from whoever entered the record.
        [ApproveBagging] = [Admin, OperationsManager, Supervisor],
        [ManageBilling] = [Admin, OperationsManager, FinanceOfficer],
        [ApproveInvoices] = [Admin, OperationsManager, FinanceOfficer],
        [ManageCosts] = [Admin, OperationsManager, FinanceOfficer],
        [ManageTariffs] = [Admin, OperationsManager],
        [ManageUsers] = [Admin],
        [ManageMasterData] = [Admin, OperationsManager, DocumentationOfficer],
        [ManageSettings] = [Admin, OperationsManager],
        [ViewPortal] = [.. AllStaff, UserRole.Client],
    };

    public static bool Has(UserRole role, string permission) => Map.TryGetValue(permission, out var roles) && roles.Contains(role);

    public static string[] For(UserRole role) => Map.Where(kv => kv.Value.Contains(role)).Select(kv => kv.Key).ToArray();

    public static void AddPolicies(AuthorizationOptions o)
    {
        foreach (var (name, roles) in Map)
            o.AddPolicy(name, p => p.RequireAuthenticatedUser().RequireRole(roles.Select(r => r.ToString())));
        // Everything not marked [AllowAnonymous] needs a signed-in user.
        o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    }
}

public static class AuthClaims
{
    public const string DisplayName = "oriento:name";
    public const string ClientId = "oriento:clientid";
    public const string Stamp = "oriento:stamp";
    public const string MustChange = "oriento:mustchange";

    public static ClaimsPrincipal Principal(AppUser u) => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
        new Claim(ClaimTypes.Name, u.Username),
        new Claim(ClaimTypes.Role, u.Role.ToString()),
        new Claim(DisplayName, u.DisplayName),
        new Claim(Stamp, u.SecurityStamp.ToString()),
        .. u.ClientId is null ? Array.Empty<Claim>() : [new Claim(ClientId, u.ClientId.Value.ToString())],
        .. u.MustChangePassword ? [new Claim(MustChange, "1")] : Array.Empty<Claim>(),
    ], CookieAuthenticationDefaults.AuthenticationScheme));

    public static int UserId(this ClaimsPrincipal p) => int.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
    public static string DisplayNameOf(this ClaimsPrincipal p) => p.FindFirstValue(DisplayName) ?? p.Identity?.Name ?? "Unknown";
    public static int? ClientIdOf(this ClaimsPrincipal p) => int.TryParse(p.FindFirstValue(ClientId), out var id) ? id : null;
    public static UserRole RoleOf(this ClaimsPrincipal p) => Enum.TryParse<UserRole>(p.FindFirstValue(ClaimTypes.Role), out var r) ? r : UserRole.Client;
    public static bool Can(this ClaimsPrincipal p, string permission) => Permissions.Has(p.RoleOf(), permission);
}

/// <summary>
/// Cookie events: answer API calls with 401/403 instead of redirecting, and re-check the user on each
/// request (one primary-key lookup) so deactivation, role changes and password resets end existing sessions.
/// </summary>
public class SessionValidator : CookieAuthenticationEvents
{
    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> ctx) { ctx.Response.StatusCode = 401; return Task.CompletedTask; }
    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> ctx) { ctx.Response.StatusCode = 403; return Task.CompletedTask; }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext ctx)
    {
        var p = ctx.Principal;
        if (p is null) { ctx.RejectPrincipal(); return; }
        var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var id = p.UserId();
        var u = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (u is null || !u.IsActive || u.SecurityStamp.ToString() != p.FindFirst(AuthClaims.Stamp)?.Value)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }
        // Role, name or client changed by an admin: refresh the cookie in place.
        if (u.Role != p.RoleOf() || u.DisplayName != p.DisplayNameOf() || u.ClientId != p.ClientIdOf() || u.MustChangePassword != p.HasClaim(c => c.Type == AuthClaims.MustChange))
        {
            ctx.ReplacePrincipal(AuthClaims.Principal(u));
            ctx.ShouldRenew = true;
        }
    }
}
