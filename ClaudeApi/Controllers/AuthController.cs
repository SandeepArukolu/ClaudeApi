using System.Security.Claims;
using ClaudeApi.Data;
using ClaudeApi.Entities;
using ClaudeApi.Models.Auth;
using ClaudeApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClaudeApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(
    AppDbContext db,
    IPasswordHasher<User> passwordHasher,
    ITokenService tokenService) : ControllerBase
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    [HttpPost("register")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        var userName = request.UserName.Trim();
        var email = request.Email.Trim().ToLowerInvariant();

        if (await db.Users.AnyAsync(u => u.UserName == userName, ct))
            return Conflict(new { message = "User name is already taken." });

        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return Conflict(new { message = "Email is already registered." });

        var user = new User
        {
            UserName = userName,
            Email = email,
            FirstName = request.FirstName?.Trim(),
            LastName = request.LastName?.Trim()
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(Me), null, ToResponse(user));
    }

    [HttpPost("login")]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {

        //john.smith Welcome@2026!
        var identifier = request.UserNameOrEmail.Trim();
        var emailKey = identifier.ToLowerInvariant();

        var user = await db.Users.FirstOrDefaultAsync(
            u => u.UserName == identifier || u.Email == emailKey, ct);

        // Same response for unknown user, wrong password, and inactive account.
        var invalid = Unauthorized(new { message = "Invalid credentials." });

        if (user is null || !user.IsActive)
            return invalid;

        if (user.LockoutEndUtc is { } lockoutEnd && lockoutEnd > DateTime.UtcNow)
            return StatusCode(StatusCodes.Status423Locked,
                new { message = "Account is temporarily locked. Try again later." });

        var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

        if (result == PasswordVerificationResult.Failed)
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= MaxFailedAttempts)
            {
                user.LockoutEndUtc = DateTime.UtcNow.Add(LockoutDuration);
                user.FailedLoginAttempts = 0;
            }
            user.UpdatedUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return invalid;
        }

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        user.FailedLoginAttempts = 0;
        user.LockoutEndUtc = null;
        user.LastLoginUtc = DateTime.UtcNow;
        user.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var (token, expiresUtc) = tokenService.CreateToken(user);
        return Ok(new LoginResponse(token, expiresUtc, ToResponse(user)));
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(id, out var userId))
            return Unauthorized();

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        return user is null ? Unauthorized() : Ok(ToResponse(user));
    }

    private static UserResponse ToResponse(User u) =>
        new(u.Id, u.UserName, u.Email, u.FirstName, u.LastName);
}
