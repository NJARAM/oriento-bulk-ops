using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Common;
using Oriento.Api.Data;
using Oriento.Api.Domain;
using Oriento.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")
                ?? throw new InvalidOperationException("ConnectionStrings:Default is not set.")));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, TerminalClock>();
builder.Services.AddScoped<NumberService>();
builder.Services.AddScoped<TariffService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<StockOperationsService>();
builder.Services.AddScoped<BillingService>();
builder.Services.AddScoped<WeighbridgeService>();
builder.Services.AddScoped<FileService>();
builder.Services.AddScoped<PnlService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<PortalService>();
builder.Services.AddScoped<TariffStatusService>();

// ---- authentication: HttpOnly session cookie, roles as claims ----
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
var keysPath = builder.Configuration["Storage:KeysPath"];
var dp = builder.Services.AddDataProtection().SetApplicationName("Oriento");
if (!string.IsNullOrWhiteSpace(keysPath)) dp.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

builder.Services.AddScoped<SessionValidator>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "oriento.session";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(builder.Configuration.GetValue("Auth:SessionHours", 10));
        o.SlidingExpiration = true;
        o.EventsType = typeof(SessionValidator);
    });
builder.Services.AddAuthorization(Permissions.AddPolicies);

// Behind nginx the connection comes from the proxy; take the client IP from X-Forwarded-For,
// trusting only private (Docker / LAN) proxy addresses.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = null; // walk back through every trusted hop (Caddy → nginx → API) to the real client
    o.KnownProxies.Clear();
    o.KnownIPNetworks.Clear();
    foreach (var net in new[] { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.0/8" })
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(net));
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Per client IP; the per-account lockout in AuthController covers password guessing on one user.
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
// A user with a temporary password may only reach /api/auth until they choose their own.
app.Use(async (ctx, next) =>
{
    if (ctx.User.HasClaim(c => c.Type == AuthClaims.MustChange)
        && ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/api/auth"))
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        await ctx.Response.WriteAsJsonAsync(new { status = 403, title = "Change your password to continue.", code = "password_change_required" });
        return;
    }
    await next();
});
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();
app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

// Apply migrations, load sample data and make sure users exist (retry while the database container starts).
using (var scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    var db = sp.GetRequiredService<AppDbContext>();
    var log = sp.GetRequiredService<ILogger<Program>>();
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await db.Database.MigrateAsync();
            await MasterDataSeeder.EnsureAsync(db);
            if (app.Configuration.GetValue("Seed:SampleData", true)) await DbSeeder.SeedAsync(db);
            await UserSeeder.EnsureAsync(db, app.Configuration, sp.GetRequiredService<IPasswordHasher<AppUser>>(), log);
            await sp.GetRequiredService<TariffStatusService>().RefreshAsync();
            break;
        }
        catch (Exception ex) when (attempt < 10 && ex is Npgsql.NpgsqlException or System.Net.Sockets.SocketException or TimeoutException)
        {
            log.LogWarning("Database not ready ({Message}); retry {Attempt}/10", ex.Message, attempt);
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}

app.Run();
