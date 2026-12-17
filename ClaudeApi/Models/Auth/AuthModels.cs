using System.ComponentModel.DataAnnotations;

namespace ClaudeApi.Models.Auth;

public class RegisterRequest
{
    [Required, StringLength(100, MinimumLength = 3)]
    public string UserName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;

    [StringLength(100)]
    public string? FirstName { get; set; }

    [StringLength(100)]
    public string? LastName { get; set; }
}

public class LoginRequest
{
    // Accepts either the user name or the email address.
    [Required]
    public string UserNameOrEmail { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public record UserResponse(int Id, string UserName, string Email, string? FirstName, string? LastName);

public record LoginResponse(string Token, DateTime ExpiresUtc, UserResponse User);
