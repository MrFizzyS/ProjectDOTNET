using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Data;

public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, bool isDevelopment)
    {
        await services.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.User, Roles.Admin })
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        await EnsureUserAsync(users,
            config["Seed:AdminUserName"] ?? "admin",
            config["Seed:AdminEmail"] ?? "admin@platform.local",
            config["Seed:AdminPassword"] ?? "Admin123!",
            Roles.Admin, Roles.User);

        if (isDevelopment)
            await EnsureUserAsync(users, "user1", "user1@platform.local", "User123!", Roles.User);
    }

    private static async Task EnsureUserAsync(UserManager<ApplicationUser> users,
        string name, string email, string password, params string[] roles)
    {
        if (await users.FindByNameAsync(name) is not null) return;
        var user = new ApplicationUser { UserName = name, Email = email, EmailConfirmed = true };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                "Seed user failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        await users.AddToRolesAsync(user, roles);
    }
}