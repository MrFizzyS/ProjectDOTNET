using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Platform.ServiceDefaults.Security;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public const string Prefix = "perm:";
    public RequirePermissionAttribute(string resource, string scope) => Policy = $"{Prefix}{resource}:{scope}";
}

public sealed class PermissionRequirement(string resource, string scope) : IAuthorizationRequirement
{
    public string Resource { get; } = resource;
    public string Scope { get; } = scope;
}

public sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var raw = context.User.FindFirst("authorization")?.Value;
        if (string.IsNullOrWhiteSpace(raw)) return Task.CompletedTask;

        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("permissions", out var permissions)) return Task.CompletedTask;

            foreach (var p in permissions.EnumerateArray())
            {
                var name = p.TryGetProperty("rsname", out var n) ? n.GetString() : null;
                if (!string.Equals(name, requirement.Resource, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.TryGetProperty("scopes", out var scopes) &&
                    scopes.EnumerateArray().Any(s => s.GetString() == requirement.Scope))
                {
                    context.Succeed(requirement);
                    return Task.CompletedTask;
                }
            }
        }
        catch (JsonException) { /* некоректний claim: доступ не надаємо */ }

        return Task.CompletedTask;
    }
}

public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options, IConfiguration configuration)
    : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(RequirePermissionAttribute.Prefix, StringComparison.Ordinal))
            return await base.GetPolicyAsync(policyName);

        var builder = new AuthorizationPolicyBuilder().RequireAuthenticatedUser();
        if (configuration["Auth:Mode"] == "Keycloak")
        {
            var parts = policyName[RequirePermissionAttribute.Prefix.Length..].Split(':', 2);
            builder.AddRequirements(new PermissionRequirement(parts[0], parts[1]));
        }
        return builder.Build();
    }
}

public static class PermissionExtensions
{
    public static IServiceCollection AddPlatformPermissions(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
        return services;
    }
}