var builder = DistributedApplication.CreateBuilder(args);

var sqlPassword = builder.AddParameter("sql-password", secret: true);
var sqlServer = builder.AddSqlServer("sql", sqlPassword)
    .WithDataVolume();

var ordersDatabase = sqlServer.AddDatabase("RpgOrdersDb");
var catalogDatabase = sqlServer.AddDatabase("CatalogDb", "RpgCatalogDb");
var identityDatabase = sqlServer.AddDatabase("IdentityDb");                       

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

IResourceBuilder<T> WithJwt<T>(IResourceBuilder<T> resource) where T : IResourceWithEnvironment =>  
    resource
        .WithEnvironment("Jwt__SecretKey", jwtSecret)
        .WithEnvironment("Jwt__Issuer", "platform-auth")
        .WithEnvironment("Jwt__Audience", "platform-api");

var authApi = builder.AddProject<Projects.Auth_Api>("auth-api")                   
    .WithHttpEndpoint(port: 5105, name: "http")
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithReference(identityDatabase).WaitFor(identityDatabase)
    .WithHttpHealthCheck("/health/live", endpointName: "http");
WithJwt(authApi);

var ordersApi = builder.AddProject<Projects.Orders_Api>("orders-api")
    .WithHttpEndpoint(port: 5101, name: "http")
    .WithHttpsEndpoint(port: 7101, name: "grpc")
    .WithReference(ordersDatabase).WaitFor(ordersDatabase)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbit).WaitFor(rabbit)
    .WithHttpHealthCheck("/health/ready", endpointName: "http");
WithJwt(ordersApi);                                                               

var catalogApi = builder.AddProject<Projects.Catalog_Api>("catalog-api")
    .WithHttpEndpoint(port: 5102, name: "http")
    .WithHttpsEndpoint(port: 7102, name: "grpc")
    .WithReference(catalogDatabase).WaitFor(catalogDatabase)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbit).WaitFor(rabbit)
    .WithHttpHealthCheck("/health/ready", endpointName: "http");
WithJwt(catalogApi);                                                              

var reviewsApi = builder.AddProject<Projects.Reviews_WebApi>("reviews-api")
    .WithHttpEndpoint(port: 5103, name: "http")
    .WithHttpsEndpoint(port: 7103, name: "grpc")
    .WithReference(reviewsDatabase).WaitFor(reviewsDatabase)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbit).WaitFor(rabbit)
    .WithHttpHealthCheck("/health/ready", endpointName: "http");
WithJwt(reviewsApi);                                                              

var aggregator = builder.AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithHttpEndpoint(port: 5104, name: "http")
    .WithReference(ordersApi).WaitFor(ordersApi)
    .WithReference(catalogApi).WaitFor(catalogApi)
    .WithReference(reviewsApi).WaitFor(reviewsApi)
    .WithReference(redis).WaitFor(redis)
    .WithHttpHealthCheck("/health/ready", endpointName: "http");
WithJwt(aggregator);                                                              

var gateway = builder.AddProject<Projects.Platform_ApiGateway>("gateway")
    .WithHttpEndpoint(port: 5000, name: "http")
    .WithReference(authApi).WaitFor(authApi)                                      
    .WithReference(ordersApi).WaitFor(ordersApi)
    .WithReference(catalogApi).WaitFor(catalogApi)
    .WithReference(reviewsApi).WaitFor(reviewsApi)
    .WithReference(aggregator).WaitFor(aggregator)
    .WithHttpHealthCheck("/health/live", endpointName: "http");
WithJwt(gateway);                                                                 

builder.Build().Run();