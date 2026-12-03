namespace Oriento.Api.Domain;

public class AppUser
{
    public int Id { get; set; }
    /// <summary>Stored lower-case; unique.</summary>
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    /// <summary>For <see cref="UserRole.Client"/> users: the client their portal is limited to.</summary>
    public int? ClientId { get; set; }
    public Client? Client { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    /// <summary>Bumped on password change, reset or deactivation; sessions issued before it are rejected.</summary>
    public int SecurityStamp { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }
    /// <summary>Consecutive wrong passwords; reset on success.</summary>
    public int FailedLogins { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
}
