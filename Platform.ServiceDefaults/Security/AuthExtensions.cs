using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Platform.ServiceDefaults.Security;

public static class AuthExtensions
{
    public static readonly string[] Scopes =
    [
        "orders.read", "orders.write", "catalog.read", "catalog.write",
        "reviews.read", "reviews.write", "aggregator.read"
    ];

    public static IServiceCollection AddPlatformJwtAuthentication(
        this IServiceCollection services, IConfiguration configuration)
    {
        var mode = configuration["Auth:Mode"] ?? "Identity";

        var auth = services.AddAuthentication(o =>
        {
            o.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
            o.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            o.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            o.DefaultForbidScheme = JwtBearerDefaults.AuthenticationScheme;
        });

        bool scopeBased;
        switch (mode)
        {
            case "Identity":
                scopeBased = false;
                var jwt = configuration.GetSection("Jwt");
                var secret = jwt["SecretKey"];
                if (string.IsNullOrWhiteSpace(secret))
                    throw new InvalidOperationException("Jwt:SecretKey is missing (set parameter 'jwt-secret' in AppHost).");
                auth.AddJwtBearer(o =>
                {
                    o.MapInboundClaims = false;
                    o.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true, ValidIssuer = jwt["Issuer"],
                        ValidateAudience = true, ValidAudience = jwt["Audience"],
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromSeconds(30),
                        NameClaimType = "unique_name",
                        RoleClaimType = "role"
                    };
                });
                break;

            case "IdentityServer":
            case "Keycloak":
                var isKeycloak = mode == "Keycloak";
                scopeBased = !isKeycloak;
                var authority = configuration["Auth:Authority"]
                    ?? throw new InvalidOperationException("Auth:Authority is missing.");
                var audience = isKeycloak ? null : configuration["Auth:Audience"];
                auth.AddJwtBearer(o =>
                {
                    o.Authority = authority;
                    o.RequireHttpsMetadata = false;
                    o.MapInboundClaims = false;
                    if (!string.IsNullOrWhiteSpace(audience)) o.Audience = audience;
                    else o.TokenValidationParameters.ValidateAudience = false;
                    o.TokenValidationParameters.NameClaimType = isKeycloak ? "preferred_username" : "name";
                    o.TokenValidationParameters.RoleClaimType = "role";
                });
                break;

            default:
                throw new InvalidOperationException($"Unknown Auth:Mode '{mode}'.");
        }

        services.AddAuthorization(o =>
        {
            foreach (var scope in Scopes)
                o.AddPolicy(scope, p =>
                {
                    p.RequireAuthenticatedUser();
                    if (scopeBased) p.RequireAssertion(ctx => HasScope(ctx.User, scope));
                });
        });

        services.AddPlatformPermissions();
        return services;
    }

    private static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.FindAll("scope").SelectMany(c => c.Value.Split(' ')).Contains(scope);
}