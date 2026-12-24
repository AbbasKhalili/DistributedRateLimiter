using DistributedRateLimiter;

using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Redis connection
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
{
    var connectionString = builder.Configuration.GetConnectionString("Redis");
    return ConnectionMultiplexer.Connect(connectionString!);
});

// Distributed rate limiter
builder.Services.AddSingleton<RedisRateLimiter>();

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

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/get-orders", async (OrderService orderService) =>
{
    return await orderService.ProcessOrderAsync(CancellationToken.None);
});

app.Run();
