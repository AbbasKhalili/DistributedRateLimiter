using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;

using Scalar.AspNetCore;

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

var app = builder.Build();

if (app.Configuration.GetValue("ApiDocumentation:Enabled", app.Environment.IsDevelopment()))
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options
        .WithTitle("Oms API")
        .WithDefaultHttpClient(ScalarTarget.JavaScript, ScalarClient.Fetch));
}

app.UseHttpsRedirection();

var summaries = new[]
{
    "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
};

app.MapGet("/weatherforecast", () =>
{
    var forecast = Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    Task.Delay(1000);
    return forecast;
})
.WithName("GetWeatherForecast")
.WithSummary("Get five days of simulated weather forecasts");

app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
