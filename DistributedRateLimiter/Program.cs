using DistributedRateLimiter;

using Microsoft.Extensions.Configuration.EnvironmentVariables;

using Microsoft.Extensions.Configuration.Json;

using RedisDistributedRateLimiter;

using Scalar.AspNetCore;

using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Development reads appsettings files only. Other environments read environment variables only.
// Host sources such as ASPNETCORE_ variables and command-line arguments stay active.
var sourcesToRemove = builder.Configuration.Sources
    .Where(source => builder.Environment.IsDevelopment()
        ? source is EnvironmentVariablesConfigurationSource
        : source is JsonConfigurationSource)
    .ToList();

foreach (var source in sourcesToRemove)
{
    builder.Configuration.Sources.Remove(source);
}

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProviderRateLimitExceptionHandler>();

// Redis connection
var redisConnectionString = builder.Configuration.GetConnectionString("Redis");

if (string.IsNullOrWhiteSpace(redisConnectionString))
{
    throw new InvalidOperationException(
        "Redis connection string is missing. Set ConnectionStrings:Redis in appsettings.Development.json for Development, or the ConnectionStrings__Redis environment variable in other environments.");
}

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(redisConnectionString));

// Distributed Rate Limiter
builder.Services.AddSingleton<IDistributedRateLimiter, RedisSlidingWindowRateLimiter>();

// Provider policy
builder.Services.AddSingleton(new RateLimitPolicy(ResourceName: "order-provider", PermitLimit: 50, Window: TimeSpan.FromSeconds(1)));

builder.Services.AddScoped<OrderService>();

// Local concurrency limit: 10 requests per Pod
builder.Services.AddSingleton(new ProviderConcurrencyGate(maxConcurrency: 10));

// Provider HttpClient
var providerBaseAddress = builder.Configuration.GetValue<string>("Provider:BaseAddress");

if (string.IsNullOrWhiteSpace(providerBaseAddress))
{
    providerBaseAddress = "http://localhost:5153";
}

builder.Services.AddHttpClient<ProviderClient>(client =>
{
    client.BaseAddress = new Uri(providerBaseAddress);
    client.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Configuration.GetValue("ApiDocumentation:Enabled", app.Environment.IsDevelopment()))
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options
        .WithTitle("Distributed Rate Limiter API")
        .WithDefaultHttpClient(ScalarTarget.JavaScript, ScalarClient.Fetch));
}

app.MapGet("/get-orders", async (OrderService orderService) =>
{
    return await orderService.ProcessOrderAsync(CancellationToken.None);
})
.WithName("GetOrders")
.WithSummary("Get orders through the rate-limited provider")
.WithDescription("The demo provider returns five weather forecasts as JSON text with a text/plain content type.");

app.Run();
