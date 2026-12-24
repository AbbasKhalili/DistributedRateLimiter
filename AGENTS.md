# Repository Guidelines

## Project Structure

`DistributedRateLimiter.slnx` contains two .NET 10 ASP.NET Core minimal APIs.

- `DistributedRateLimiter/` exposes `GET /get-orders`. `OrderService.cs` creates a unique ID for each outbound attempt. `ProviderClient` in `ProviderService.cs` acquires a local concurrency slot before requesting a permit from Redis.
- `RedisRateLimiter.cs` embeds the Lua script that enforces a sliding window across instances. `ProviderConcurrencyGate.cs` limits concurrent calls within one instance.
- `Oms/` simulates the provider through `GET /weatherforecast`. Each project defines its routes in `Program.cs` and launch profiles in `Properties/launchSettings.json`.

## Build and Run Locally

Install the .NET 10 SDK and start a local Redis instance. Run these commands from the repository root in PowerShell.

1. `dotnet build DistributedRateLimiter.slnx` restores packages and builds both APIs.
2. `dotnet run --project Oms --launch-profile http` starts the provider on port 5153.
3. In a second terminal, set `$env:ConnectionStrings__Redis = "localhost:6379"` to use local Redis. Keep credentials out of tracked settings.
4. `dotnet run --project DistributedRateLimiter --no-launch-profile --urls http://localhost:5065` starts the limiter outside the Development profile, which maps OpenAPI without registering its services.

## Coding Style

Follow `.editorconfig`. Use UTF-8, LF endings, four spaces for C# and two for JSON and project files. Prefer file-scoped namespaces and put opening braces on separate lines. Use PascalCase for types and methods, `_camelCase` for private instance fields and the `Async` suffix for asynchronous methods.

## Testing

The solution has no test project or coverage threshold. Run `Invoke-RestMethod http://localhost:5065/get-orders` and expect five forecasts. The limiter’s `.http` example still uses the provider route.

For limiter changes, check that a duplicate attempt ID consumes only one permit, the 51st distinct attempt within one second is denied, and failures release local slots.

## Commits and Pull Requests

The only commit is `init`. Use a short imperative subject such as `Release provider slot on cancellation`. Describe the behavior change, link relevant issues and include verification steps and results.

## Agent Instructions

For structural codebase exploration, use the installed `codebase-memory` skill.
