using System.Security.Claims;
using Auth.Api.Contracts;
using Auth.Api.Data;
using Auth.Api.Options;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Auth.Api.Controllers;

[ApiController, Route("auth")]
public sealed class AuthController(
    UserManager<ApplicationUser> users,
    IJwtTokenService jwt,
    RefreshTokenService refreshTokens,
    IAppEmailSender email,
    IOptions<JwtOptions> jwtOptions,
    IHostEnvironment env) : ControllerBase
{
    private const string RefreshCookie = "refreshToken";

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var user = new ApplicationUser { UserName = request.Username, Email = request.Email };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded) return IdentityProblem(result);

        await users.AddToRoleAsync(user, Roles.User);
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        await email.SendEmailConfirmationAsync(user, token);

        return StatusCode(StatusCodes.Status201Created, new
        {
            id = user.Id, user.UserName, user.Email,
            message = "Registered. Confirm your email before login.",
            devVerificationToken = env.IsDevelopment() ? token : null
        });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await users.FindByNameAsync(request.UserName)
                   ?? await users.FindByEmailAsync(request.UserName);
        if (user is null) return Problem(statusCode: 401, title: "Invalid credentials");

        if (await users.IsLockedOutAsync(user))
            return Problem(statusCode: 423, title: "Account is locked. Try again later.");

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return Problem(statusCode: 401, title: "Invalid credentials");
        }
        await users.ResetAccessFailedCountAsync(user);

        if (!user.EmailConfirmed)
            return Problem(statusCode: 403, title: "Email is not confirmed");

        var pair = await refreshTokens.IssueAsync(user.Id, Ip());
        return await RespondAsync(user, pair.Raw, pair.Entity.ExpiresAt);
    }

    [HttpPost("refresh-token")]
    public async Task<IActionResult> Refresh()
    {
        if (!Request.Cookies.TryGetValue(RefreshCookie, out var raw) || string.IsNullOrWhiteSpace(raw))
            return Problem(statusCode: 401, title: "Refresh token is missing");

        var rotated = await refreshTokens.RotateAsync(raw, Ip());
        if (rotated is null)
        {
            ClearRefreshCookie();
            return Problem(statusCode: 401, title: "Refresh token is invalid, expired or revoked");
        }

        var user = await users.FindByIdAsync(rotated.Value.Entity.UserId);
        if (user is null || !user.EmailConfirmed || await users.IsLockedOutAsync(user))
        {
            await refreshTokens.RevokeAllAsync(rotated.Value.Entity.UserId);
            ClearRefreshCookie();
            return Problem(statusCode: 401, title: "User is not allowed");
        }
        return await RespondAsync(user, rotated.Value.Raw, rotated.Value.Entity.ExpiresAt);
    }

    [Authorize, HttpPost("revoke-token")]
    public async Task<IActionResult> Revoke([FromBody] RevokeTokenRequest? request)
    {
        var raw = request?.RefreshToken ?? Request.Cookies[RefreshCookie];
        if (string.IsNullOrWhiteSpace(raw)) return Problem(statusCode: 400, title: "Refresh token is required");

        var ok = await refreshTokens.RevokeAsync(raw, CurrentUserId()!, User.IsInRole(Roles.Admin));
        return ok ? NoContent() : Problem(statusCode: 404, title: "Token not found");
    }

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Request.Cookies.TryGetValue(RefreshCookie, out var raw) && !string.IsNullOrWhiteSpace(raw))
            await refreshTokens.RevokeAsync(raw, CurrentUserId()!, User.IsInRole(Roles.Admin));
        ClearRefreshCookie();
        return NoContent();
    }

    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request)
    {
        var user = await users.FindByIdAsync(request.UserId);
        if (user is null) return Problem(statusCode: 400, title: "Invalid token");

        var result = await users.ConfirmEmailAsync(user, request.Token);
        if (!result.Succeeded) return Problem(statusCode: 400, title: "Invalid or expired token");

        await users.UpdateSecurityStampAsync(user);
        return Ok(new { message = "Email confirmed" });
    }

    [HttpPost("resend-verification")]
    public async Task<IActionResult> ResendVerification(EmailRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email);
        string? token = null;
        if (user is not null && !user.EmailConfirmed)
        {
            token = await users.GenerateEmailConfirmationTokenAsync(user);
            await email.SendEmailConfirmationAsync(user, token);
        }
        return Accepted(new { message = "If the account exists, a letter was sent.",
            devVerificationToken = env.IsDevelopment() ? token : null });
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(EmailRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email);
        string? token = null;
        if (user is not null && user.EmailConfirmed)
        {
            token = await users.GeneratePasswordResetTokenAsync(user);
            await email.SendPasswordResetAsync(user, token);
        }
        return Accepted(new { message = "If the account exists, a letter was sent.",
            devResetToken = env.IsDevelopment() ? token : null });
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null) return Problem(statusCode: 400, title: "Invalid token");

        var result = await users.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded) return IdentityProblem(result);

        await users.SetLockoutEndDateAsync(user, null);
        await refreshTokens.RevokeAllAsync(user.Id);
        return Ok(new { message = "Password was reset" });
    }

    [Authorize, HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        var user = await users.FindByIdAsync(CurrentUserId()!);
        if (user is null) return Problem(statusCode: 401, title: "Unknown user");

        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded) return IdentityProblem(result);

        await refreshTokens.RevokeAllAsync(user.Id);
        ClearRefreshCookie();
        return NoContent();
    }

    private async Task<IActionResult> RespondAsync(ApplicationUser user, string rawRefresh, DateTime refreshExpires)
    {
        var roles = await users.GetRolesAsync(user);
        var access = jwt.GenerateAccessToken(user, roles);
        Response.Cookies.Append(RefreshCookie, rawRefresh, new CookieOptions
        {
            HttpOnly = true,
            Secure = !env.IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            Expires = refreshExpires,
            Path = "/auth"
        });
        return Ok(new AuthResponse(access, "Bearer", jwtOptions.Value.AccessTokenMinutes * 60,
            user.Id, user.UserName!, roles));
    }

    private void ClearRefreshCookie() => Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = "/auth" });
    private string? CurrentUserId() => User.FindFirstValue("sub");
    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();

    private IActionResult IdentityProblem(IdentityResult result)
    {
        foreach (var e in result.Errors) ModelState.AddModelError(e.Code, e.Description);
        return ValidationProblem(ModelState);
    }
}