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

// Redis connection
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
{
    var connectionString = builder.Configuration.GetConnectionString("Redis");
    return ConnectionMultiplexer.Connect(connectionString!);
});

// Distributed Rate Limiter
builder.Services.AddSingleton<IDistributedRateLimiter, RedisSlidingWindowRateLimiter>();

// Provider policy
builder.Services.AddSingleton(new RateLimitPolicy(ResourceName: "order-provider", PermitLimit: 50, Window: TimeSpan.FromSeconds(1)));

builder.Services.AddScoped<OrderService>();

// Local concurrency limit: 10 requests per Pod
builder.Services.AddSingleton(new ProviderConcurrencyGate(maxConcurrency: 10));

// Provider HttpClient
builder.Services.AddHttpClient<ProviderClient>(client =>
{
    client.BaseAddress = new Uri("http://localhost:5153");
    client.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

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
