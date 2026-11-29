var builder = DistributedApplication.CreateBuilder(args);
IResourceBuilder<ProjectResource> WithGrpc(IResourceBuilder<ProjectResource> resource, int port) =>
    builder.ExecutionContext.IsRunMode
        ? resource.WithHttpsEndpoint(port: port, name: "grpc")
        : resource;

var sqlPassword = builder.AddParameter("sql-password", secret: true);
var sqlServer = builder.AddSqlServer("sql", sqlPassword)
    .WithDataVolume();

var ordersDatabase = sqlServer.AddDatabase("RpgOrdersDb");
var catalogDatabase = sqlServer.AddDatabase("CatalogDb", "RpgCatalogDb");
var identityDatabase = sqlServer.AddDatabase("IdentityDb");
var identityServerDatabase = sqlServer.AddDatabase("IdentityServerDb");

var mongoServer = builder.AddMongoDB("mongo")
    .WithDataVolume();
var reviewsDatabase = mongoServer.AddDatabase("ReviewsDb", "rpg_content");

var redis = builder.AddRedis("redis")
    .WithDataVolume()
    .WithRedisInsight();

var rabbitPassword = builder.AddParameter("rabbit-password", secret: true);
var rabbit = builder.AddRabbitMQ("messaging", password: rabbitPassword)
    .WithDataVolume()
    .WithManagementPlugin(port: 15672);

var jwtSecret = builder.AddParameter("jwt-secret", secret: true);
var aggregatorSecret = builder.AddParameter("aggregator-secret", secret: true);
var postmanSecret = builder.AddParameter("postman-secret", secret: true);

var authMode = builder.Configuration["Auth:Mode"] ?? "Identity";
const string IdentityServerUrl = "http://localhost:5200";
const string KeycloakUrl = "http://localhost:8080";                               
const string KeycloakRealmUrl = KeycloakUrl + "/realms/platform";                 

IResourceBuilder<KeycloakResource>? keycloak = null;
if (authMode == "Keycloak")
{
    var keycloakAdminPassword = builder.AddParameter("keycloak-admin-password", secret: true);
    keycloak = builder.AddKeycloak("keycloak", 8080, adminPassword: keycloakAdminPassword)
        .WithDataVolume();
}

IResourceBuilder<T> WithJwt<T>(IResourceBuilder<T> resource) where T : IResourceWithEnvironment =>
    resource
        .WithEnvironment("Jwt__SecretKey", jwtSecret)
        .WithEnvironment("Jwt__Issuer", "platform-auth")
        .WithEnvironment("Jwt__Audience", "platform-api");

IResourceBuilder<T> WithAuth<T>(IResourceBuilder<T> resource, string? audience) where T : IResourceWithEnvironment
{
    resource.WithEnvironment("Auth__Mode", authMode);
    if (authMode == "IdentityServer")
    {
        resource.WithEnvironment("Auth__Authority", IdentityServerUrl);
        if (audience is not null) resource.WithEnvironment("Auth__Audience", audience);
    }
    else if (authMode == "Keycloak" && keycloak is not null)                       
    {
        resource.WithEnvironment("Auth__Authority", KeycloakRealmUrl);
        resource.WithReference(keycloak);
    }
    return resource;
}

var identityServer = builder.AddProject<Projects.Platform_IdentityServer>("identity-server")
    .WithHttpEndpoint(port: 5200, name: "http")
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Clients__AggregatorSecret", aggregatorSecret)
    .WithEnvironment("Clients__PostmanSecret", postmanSecret)
    .WithReference(identityServerDatabase).WaitFor(identityServerDatabase)
    .WithHttpHealthCheck("/health/live", endpointName: "http");

// ---------- Сервіси ----------
var authApi = builder.AddProject<Projects.Auth_Api>("auth-api")
    .WithHttpEndpoint(port: 5105, name: "http")
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Auth__Mode", "Identity")
    .WithReference(identityDatabase).WaitFor(identityDatabase)
    .WithHttpHealthCheck("/health/live", endpointName: "http");
WithJwt(authApi);

var ordersApi = WithGrpc(
        builder.AddProject<Projects.Orders_Api>("orders-api")
            .WithHttpEndpoint(port: 5101, name: "http"),
        7101)
    .WithReference(ordersDatabase).WaitFor(ordersDatabase)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbit).WaitFor(rabbit)
    .WithHttpHealthCheck("/health/ready", endpointName: "http");
WithJwt(ordersApi);
WithAuth(ordersApi, "orders-api");

var catalogApi = WithGrpc(
        builder.AddProject<Projects.Catalog_Api>("catalog-api")
            .WithHttpEndpoint(port: 5102, name: "http"),
        7102)
    .WithReference(catalogDatabase).WaitFor(catalogDatabase)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbit).WaitFor(rabbit)
    .WithHttpHealthCheck("/health/ready", endpointName: "http");
WithJwt(catalogApi);
WithAuth(catalogApi, "catalog-api");

var reviewsApi = WithGrpc(
        builder.AddProject<Projects.Reviews_WebApi>("reviews-api")
            .WithHttpEndpoint(port: 5103, name: "http"),
        7103)
    .WithReference(reviewsDatabase).WaitFor(reviewsDatabase)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbit).WaitFor(rabbit)
    .WithHttpHealthCheck("/health/ready", endpointName: "http");
WithJwt(reviewsApi);
WithAuth(reviewsApi, "reviews-api");

var paymentsApi = builder.AddProject<Projects.Payments_Api>("payments-api")        
    .WithHttpEndpoint(port: 5106, name: "http")
    .WithHttpHealthCheck("/health/live", endpointName: "http");
WithJwt(paymentsApi);
WithAuth(paymentsApi, "payments-api");

var aggregator = builder.AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithHttpEndpoint(port: 5104, name: "http")
    .WithReference(ordersApi).WaitFor(ordersApi)
    .WithReference(catalogApi).WaitFor(catalogApi)
    .WithReference(reviewsApi).WaitFor(reviewsApi)
    .WithReference(redis).WaitFor(redis)
    .WithEnvironment("Auth__ClientId", "aggregator")
    .WithEnvironment("Auth__ClientSecret", aggregatorSecret)
    .WithHttpHealthCheck("/health/ready", endpointName: "http");
WithJwt(aggregator);
WithAuth(aggregator, "aggregator-api");

var gateway = builder.AddProject<Projects.Platform_ApiGateway>("gateway")
    .WithHttpEndpoint(port: 5000, name: "http")
    .WithReference(authApi).WaitFor(authApi)
    .WithReference(ordersApi).WaitFor(ordersApi)
    .WithReference(catalogApi).WaitFor(catalogApi)
    .WithReference(reviewsApi).WaitFor(reviewsApi)
    .WithReference(paymentsApi).WaitFor(paymentsApi)                               
    .WithReference(aggregator).WaitFor(aggregator)
    .WithHttpHealthCheck("/health/live", endpointName: "http");
WithJwt(gateway);
WithAuth(gateway, null);

builder.Build().Run();