using Duende.IdentityServer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Platform.IdentityServer.Data;
using Platform.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

var cs = builder.Configuration.GetConnectionString("IdentityServerDb")
    ?? "Server=localhost;Database=IdentityServerDb_Design;Integrated Security=True;TrustServerCertificate=True";
var migrationsAssembly = typeof(Program).Assembly.GetName().Name;

builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlServer(cs));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
{
    o.Password.RequiredLength = 8;
    o.Password.RequireNonAlphanumeric = false;
    o.User.RequireUniqueEmail = true;
    o.Lockout.MaxFailedAccessAttempts = 5;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.AddIdentityServer(o =>
{
    o.IssuerUri = "http://localhost:5200";
    o.Authentication.CookieSameSiteMode = SameSiteMode.Lax; 
    o.Events.RaiseErrorEvents = true;
    o.Events.RaiseFailureEvents = true;
    o.Events.RaiseSuccessEvents = true;
})
.AddConfigurationStore(o =>
    o.ConfigureDbContext = b => b.UseSqlServer(cs, s => s.MigrationsAssembly(migrationsAssembly)))
.AddOperationalStore(o =>
{
    o.ConfigureDbContext = b => b.UseSqlServer(cs, s => s.MigrationsAssembly(migrationsAssembly));
    o.EnableTokenCleanup = true;
})
.AddAspNetIdentity<ApplicationUser>();

builder.Services.AddRazorPages();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
    await Seeder.SeedAsync(scope.ServiceProvider, app.Configuration);

app.UseStaticFiles();
app.UseRouting();
app.UseIdentityServer();
app.UseAuthorization();
app.MapRazorPages();
app.MapGet("/", () => "Platform IdentityServer");
app.MapDefaultEndpoints();
app.Run();