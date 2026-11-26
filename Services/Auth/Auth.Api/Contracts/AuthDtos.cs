using System.ComponentModel.DataAnnotations;

namespace Auth.Api.Contracts;

public sealed class RegisterRequest
{
    [Required, MinLength(3), MaxLength(64)] public string Username { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Password { get; set; } = "";
}
public sealed class LoginRequest
{
    [Required] public string UserName { get; set; } = "";
    [Required] public string Password { get; set; } = "";
}
public sealed class RevokeTokenRequest { public string? RefreshToken { get; set; } }
public sealed class VerifyEmailRequest
{
    [Required] public string UserId { get; set; } = "";
    [Required] public string Token { get; set; } = "";
}
public sealed class EmailRequest { [Required, EmailAddress] public string Email { get; set; } = ""; }
public sealed class ResetPasswordRequest
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Token { get; set; } = "";
    [Required] public string NewPassword { get; set; } = "";
}
public sealed class ChangePasswordRequest
{
    [Required] public string CurrentPassword { get; set; } = "";
    [Required] public string NewPassword { get; set; } = "";
}
public sealed class UpdateProfileRequest
{
    [MaxLength(128)] public string? FullName { get; set; }
    [Phone] public string? PhoneNumber { get; set; }
}
public sealed class AssignRoleRequest { [Required] public string Role { get; set; } = ""; }

public sealed record AuthResponse(string AccessToken, string TokenType, int ExpiresInSeconds,
    string UserId, string UserName, IList<string> Roles);
public sealed record UserDto(string Id, string? UserName, string? Email, bool EmailConfirmed,
    string? FullName, string? PhoneNumber, IList<string> Roles);