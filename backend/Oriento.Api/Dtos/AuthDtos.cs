using System.ComponentModel.DataAnnotations;
using Oriento.Api.Domain;

namespace Oriento.Api.Dtos;

public record LoginRequest([Required, MaxLength(60)] string Username, [Required, MaxLength(200)] string Password);

public record ChangePasswordRequest([Required] string CurrentPassword, [Required, MaxLength(200)] string NewPassword);

public record MeDto(int Id, string Username, string DisplayName, UserRole Role, string? ClientName, bool MustChangePassword, string[] Permissions);

public record UserDto(int Id, string Username, string DisplayName, UserRole Role, string? ClientName, bool IsActive,
    bool MustChangePassword, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt);

public record CreateUserRequest(
    [Required, MaxLength(60), RegularExpression(@"^[a-zA-Z0-9._-]{3,60}$", ErrorMessage = "Username: 3-60 letters, digits, dot, dash or underscore")] string Username,
    [Required, MaxLength(120)] string DisplayName,
    UserRole Role,
    [MaxLength(160)] string? ClientName,
    [Required, MaxLength(200)] string Password);

public record UpdateUserRequest([Required, MaxLength(120)] string DisplayName, UserRole Role, [MaxLength(160)] string? ClientName, bool IsActive);

public record ResetPasswordRequest([Required, MaxLength(200)] string NewPassword);

public record RoleInfoDto(UserRole Role, string Label, string[] Permissions);
