using System.Security.Claims;
using Auth.Api.Contracts;
using Auth.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Controllers;

[ApiController, Route("users"), Authorize]
public sealed class UsersController(
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roleManager,
    ApplicationDbContext db) : ControllerBase
{
    [HttpGet, Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<IEnumerable<UserDto>>> GetAll(CancellationToken ct)
    {
        var list = await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync(ct);
        var result = new List<UserDto>();
        foreach (var u in list) result.Add(await ToDto(u));
        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<UserDto>> Get(string id)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var user = await users.FindByIdAsync(id);
        return user is null ? NotFound() : Ok(await ToDto(user));
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<UserDto>> Update(string id, UpdateProfileRequest request)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();

        user.FullName = request.FullName;
        user.PhoneNumber = request.PhoneNumber;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(e.Code, e.Description);
            return ValidationProblem(ModelState);
        }
        return Ok(await ToDto(user));
    }

    [HttpDelete("{id}"), Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        await users.DeleteAsync(user);
        return NoContent();
    }

    [HttpGet("{id}/refresh-tokens")]
    public async Task<IActionResult> GetRefreshTokens(string id, CancellationToken ct)
    {
        if (!IsOwnerOrAdmin(id)) return Forbid();
        var tokens = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.UserId == id).OrderByDescending(t => t.CreatedAt)
            .Select(t => new { t.Id, t.CreatedAt, t.ExpiresAt, t.RevokedAt, t.CreatedByIp,
                               IsActive = t.RevokedAt == null && t.ExpiresAt > DateTime.UtcNow })
            .ToListAsync(ct);
        return Ok(tokens);
    }

    [HttpGet("{id}/roles")]
    public async Task<IActionResult> GetRoles(string id)
    {
        var user = await users.FindByIdAsync(id);
        return user is null ? NotFound() : Ok(await users.GetRolesAsync(user));
    }

    [HttpPost("{id}/roles"), Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AddRole(string id, AssignRoleRequest request)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (!await roleManager.RoleExistsAsync(request.Role))
            return Problem(statusCode: 400, title: $"Role '{request.Role}' does not exist");
        if (!await users.IsInRoleAsync(user, request.Role))
            await users.AddToRoleAsync(user, request.Role);
        return Ok(await users.GetRolesAsync(user));
    }

    [HttpDelete("{id}/roles/{role}"), Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RemoveRole(string id, string role)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        await users.RemoveFromRoleAsync(user, role);
        return Ok(await users.GetRolesAsync(user));
    }

    private bool IsOwnerOrAdmin(string id) =>
        User.IsInRole(Roles.Admin) || string.Equals(User.FindFirstValue("sub"), id, StringComparison.Ordinal);

    private async Task<UserDto> ToDto(ApplicationUser u) =>
        new(u.Id, u.UserName, u.Email, u.EmailConfirmed, u.FullName, u.PhoneNumber, await users.GetRolesAsync(u));
}