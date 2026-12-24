using DistributedRateLimiter;

using RedisDistributedRateLimiter;

using Scalar.AspNetCore;

using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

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
