using Pulumi;
using Keycloak = Pulumi.Keycloak;

return await Deployment.RunAsync(() =>
{
    var cfg = new Config();
    var kcUrl = cfg.Get("kcUrl") ?? "http://localhost:8080";

    var provider = new Keycloak.Provider("kc", new Keycloak.ProviderArgs
    {
        Url = kcUrl,
        ClientId = "admin-cli",
        Username = cfg.Get("kcAdminUser") ?? "admin",
        Password = cfg.RequireSecret("kcAdminPassword"),
        BasePath = ""            
    });
    var opts = new CustomResourceOptions { Provider = provider };

    var realm = new Keycloak.Realm("platform", new Keycloak.RealmArgs
    {
        RealmName = "platform",
        DisplayName = "Platform",
        Enabled = true
    }, opts);

    var roles = PermissionMatrix.Roles.ToDictionary(
        r => r,
        r => new Keycloak.Role($"role-{r}", new Keycloak.RoleArgs { RealmId = realm.Id, Name = r }, opts));

    var resourceServers = new Dictionary<string, Output<string>>();
    foreach (var (api, scopeMap) in PermissionMatrix.Apis)
    {
        var rs = realm.ResourceServer($"{api}-api", opts);
        resourceServers[$"{api}-api"] = rs.Id;

        var scopes = scopeMap.Keys.ToDictionary(
            s => s,
            s => new Keycloak.OpenId.ClientAuthorizationScope($"{api}-{s}-scope",
                new Keycloak.OpenId.ClientAuthorizationScopeArgs
                {
                    RealmId = realm.Id,
                    ResourceServerId = rs.ResourceServerId,
                    Name = s
                }, opts));

        _ = new Keycloak.OpenId.ClientAuthorizationResource($"{api}-resource",
            new Keycloak.OpenId.ClientAuthorizationResourceArgs
            {
                RealmId = realm.Id,
                ResourceServerId = rs.ResourceServerId,
                Name = api,
                DisplayName = api,
                Scopes = scopeMap.Keys.ToArray()
            },
            new CustomResourceOptions
            {
                Provider = provider,
                DependsOn = scopes.Values.Cast<Resource>().ToList()
            });

        foreach (var (scope, allowedRoles) in scopeMap)
        {
            var roleList = new InputList<Keycloak.OpenId.Inputs.ClientRolePolicyRoleArgs>();
            foreach (var r in allowedRoles)
                roleList.Add(new Keycloak.OpenId.Inputs.ClientRolePolicyRoleArgs
                {
                    Id = roles[r].Id,
                    Required = false
                });

            var policy = new Keycloak.OpenId.ClientRolePolicy($"{api}-{scope}-policy",
                new Keycloak.OpenId.ClientRolePolicyArgs
                {
                    RealmId = realm.Id,
                    ResourceServerId = rs.ResourceServerId,
                    Name = $"{api}-{scope}-roles",
                    DecisionStrategy = "UNANIMOUS",
                    Logic = "POSITIVE",
                    Type = "role",
                    Roles = roleList
                }, opts);

            _ = new Keycloak.OpenId.ClientAuthorizationPermission($"{api}-{scope}-permission",
                new Keycloak.OpenId.ClientAuthorizationPermissionArgs
                {
                    RealmId = realm.Id,
                    ResourceServerId = rs.ResourceServerId,
                    Name = $"{api}-{scope}",
                    DecisionStrategy = "UNANIMOUS",
                    Type = "scope",
                    Policies = { policy.Id },
                    Scopes = { scopes[scope].Id }
                }, opts);
        }
    }

    var postman = realm.AuthCodeClient("postman",
        ["https://oauth.pstmn.io/v1/callback", "https://oauth.pstmn.io/v1/browser-callback"], opts);
    var swagger = realm.AuthCodeClient("swagger",
        ["http://localhost:5101/swagger/oauth2-redirect.html",
         "http://localhost:5102/swagger/oauth2-redirect.html",
         "http://localhost:5103/swagger/oauth2-redirect.html",
         "http://localhost:5104/swagger/oauth2-redirect.html"], opts);
    var aggregator = realm.ServiceClient("aggregator-service", opts);

    foreach (var role in PermissionMatrix.Roles)
    {
        var username = $"{role}1";
        var user = new Keycloak.User($"user-{username}", new Keycloak.UserArgs
        {
            RealmId = realm.Id,
            Username = username,
            Enabled = true,
            Email = $"{username}@platform.local",
            EmailVerified = true,
            FirstName = role,
            LastName = "Tester",
            InitialPassword = new Keycloak.Inputs.UserInitialPasswordArgs
            {
                Value = "Test123!",
                Temporary = false
            }
        }, opts);

        _ = new Keycloak.UserRoles($"userroles-{username}", new Keycloak.UserRolesArgs
        {
            RealmId = realm.Id,
            UserId = user.Id,
            RoleIds = { roles[role].Id }
        }, opts);
    }

    return new Dictionary<string, object?>
    {
        ["realm"] = realm.RealmName,
        ["issuer"] = Output.Format($"{kcUrl}/realms/platform"),
        ["tokenEndpoint"] = Output.Format($"{kcUrl}/realms/platform/protocol/openid-connect/token"),
        ["resourceServers"] = Output.Create(string.Join(", ", resourceServers.Keys)),
        ["postmanClientId"] = postman.ClientId,
        ["swaggerClientId"] = swagger.ClientId,
        ["aggregatorClientId"] = aggregator.ClientId,
        ["aggregatorClientSecret"] = Output.CreateSecret(aggregator.ClientSecret),
        ["permissionMatrix"] = PermissionMatrix.Describe()
    };
});