using Duende.IdentityServer.EntityFramework.DbContexts;
using Duende.IdentityServer.EntityFramework.Mappers;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Platform.IdentityServer.Data;

public static class Seeder
{
    public static async Task SeedAsync(IServiceProvider sp, IConfiguration cfg)
    {
        await sp.GetRequiredService<PersistedGrantDbContext>().Database.MigrateAsync();
        await sp.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
        var conf = sp.GetRequiredService<ConfigurationDbContext>();
        await conf.Database.MigrateAsync();

        if (!await conf.IdentityResources.AnyAsync())
            conf.IdentityResources.AddRange(Config.IdentityResources.Select(x => x.ToEntity()));
        if (!await conf.ApiScopes.AnyAsync())
            conf.ApiScopes.AddRange(Config.ApiScopes.Select(x => x.ToEntity()));
        if (!await conf.ApiResources.AnyAsync())
            conf.ApiResources.AddRange(Config.ApiResources.Select(x => x.ToEntity()));
        if (!await conf.Clients.AnyAsync())
            conf.Clients.AddRange(Config.Clients(cfg).Select(x => x.ToEntity()));
        await conf.SaveChangesAsync();

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        await EnsureUser(users, "alice", "alice@platform.local", "Alice123!");
        await EnsureUser(users, "bob", "bob@platform.local", "Bob12345!");
    }

    private static async Task EnsureUser(UserManager<ApplicationUser> users, string name, string email, string pwd)
    {
        if (await users.FindByNameAsync(name) is not null) return;
        var r = await users.CreateAsync(new ApplicationUser { UserName = name, Email = email, EmailConfirmed = true }, pwd);
        if (!r.Succeeded)
            throw new InvalidOperationException(string.Join("; ", r.Errors.Select(e => e.Description)));
    }
}