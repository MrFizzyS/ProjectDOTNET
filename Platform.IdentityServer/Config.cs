using Duende.IdentityServer;
using Duende.IdentityServer.Models;

namespace Platform.IdentityServer;

public static class Config
{
    public static readonly string[] ApiScopeNames =
    [
        "orders.read", "orders.write", "catalog.read", "catalog.write",
        "reviews.read", "reviews.write", "aggregator.read"
    ];

    public static IEnumerable<IdentityResource> IdentityResources =>
        [new IdentityResources.OpenId(), new IdentityResources.Profile()];

    public static IEnumerable<ApiScope> ApiScopes =>
        ApiScopeNames.Select(s => new ApiScope(s, s));

    public static IEnumerable<ApiResource> ApiResources =>
    [
        new("orders-api", "Orders API")         { Scopes = { "orders.read", "orders.write" } },
        new("catalog-api", "Catalog API")       { Scopes = { "catalog.read", "catalog.write" } },
        new("reviews-api", "Reviews API")       { Scopes = { "reviews.read", "reviews.write" } },
        new("aggregator-api", "Aggregator API") { Scopes = { "aggregator.read" } }
    ];

    public static IEnumerable<Client> Clients(IConfiguration cfg)
    {
        var aggregatorSecret = cfg["Clients:AggregatorSecret"]
            ?? throw new InvalidOperationException("Clients:AggregatorSecret is missing");
        var postmanSecret = cfg["Clients:PostmanSecret"]
            ?? throw new InvalidOperationException("Clients:PostmanSecret is missing");

        string[] userScopes =
        [
            IdentityServerConstants.StandardScopes.OpenId,
            IdentityServerConstants.StandardScopes.Profile,
            ..ApiScopeNames
        ];

        return
        [
            new Client
            {
                ClientId = "postman",
                ClientName = "Postman",
                AllowedGrantTypes = GrantTypes.Code,
                RequirePkce = true,
                ClientSecrets = { new Secret(postmanSecret.Sha256()) },
                RedirectUris = { "https://oauth.pstmn.io/v1/callback", "https://oauth.pstmn.io/v1/browser-callback" },
                AllowedScopes = userScopes,
                AllowOfflineAccess = true,
                RequireConsent = false
            },
            new Client
            {
                ClientId = "aggregator",
                ClientName = "Platform Aggregator",
                AllowedGrantTypes = GrantTypes.ClientCredentials,
                ClientSecrets = { new Secret(aggregatorSecret.Sha256()) },
                AllowedScopes = { "orders.read", "catalog.read", "reviews.read" }
            },
            new Client
            {
                ClientId = "swagger",
                ClientName = "Swagger UI",
                AllowedGrantTypes = GrantTypes.Code,
                RequirePkce = true,
                RequireClientSecret = false,
                RequireConsent = false,
                AllowedCorsOrigins = { "http://localhost:5101", "http://localhost:5102", "http://localhost:5103", "http://localhost:5104" },
                RedirectUris =
                {
                    "http://localhost:5101/swagger/oauth2-redirect.html",
                    "http://localhost:5102/swagger/oauth2-redirect.html",
                    "http://localhost:5103/swagger/oauth2-redirect.html",
                    "http://localhost:5104/swagger/oauth2-redirect.html"
                },
                AllowedScopes = userScopes
            }
        ];
    }
}