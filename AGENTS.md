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
3. In a second terminal, start the limiter in Development with `dotnet run --project DistributedRateLimiter --launch-profile http`. Development reads configuration from the `appsettings` files only. `appsettings.Development.json` sets `ConnectionStrings:Redis` to `localhost:6379`. Environment variables are ignored in Development.
4. To run the limiter outside Development instead, set `$env:ConnectionStrings__Redis = "localhost:6379"` and run `dotnet run --project DistributedRateLimiter --no-launch-profile --urls http://localhost:5065`. Outside Development the APIs read configuration from environment variables only (`Section__Key` form), do not load the `appsettings` files, and OpenAPI is off unless `ApiDocumentation__Enabled=true`. Keep credentials out of tracked settings.

For containers, each project has a `Dockerfile` (`.NET 10` SDK and ASP.NET images) and a `docker-compose.yml`. `DistributedRateLimiter/docker-compose.yml` starts Redis, Oms and the limiter on port 5065. `Oms/docker-compose.yml` starts Oms on port 5153. The images run in Production, so they read configuration from environment variables only, including `ConnectionStrings__Redis` and `Provider__BaseAddress` for the limiter. Run `docker compose -f <project>/docker-compose.yml up -d --build` from the repository root.

## Coding Style

Follow `.editorconfig`. Use UTF-8, LF endings, four spaces for C# and two for JSON and project files. Prefer file-scoped namespaces and put opening braces on separate lines. Use PascalCase for types and methods, `_camelCase` for private instance fields and the `Async` suffix for asynchronous methods.

## Testing

`tests/DistributedRateLimiter.Tests.Unit` is an xunit.v3 test project. It uses NSubstitute for mocks and FluentAssertions for assertions. Run all tests from the repository root with `dotnet test DistributedRateLimiter.slnx` or `dotnet test tests/DistributedRateLimiter.Tests.Unit/DistributedRateLimiter.Tests.Unit.csproj`. xunit.v3 uses Microsoft Testing Platform, and `global.json` enables that runner for `dotnet test`. The unit tests mock Redis, so they do not need a Redis instance. `tests/DistributedRateLimiter.Tests.Integration` runs `RedisSlidingWindowRateLimiter` against a real Redis instance. It reads `ConnectionStrings__Redis`, or uses `localhost:6379` when that variable is not set. The integration tests check that a duplicate attempt ID uses one permit and that the 51st request within one second is denied. Start Redis before you run `dotnet test`. There is no coverage threshold.

Run `Invoke-RestMethod http://localhost:5065/get-orders` and expect five forecasts. The limiter’s `.http` example still uses the provider route.

For limiter changes, check that a duplicate attempt ID consumes only one permit, the 51st distinct attempt within one second is denied, and failures release local slots.

## Commits and Pull Requests

The only commit is `init`. Use a short imperative subject such as `Release provider slot on cancellation`. Describe the behavior change, link relevant issues and include verification steps and results.

## Agent Instructions

For structural codebase exploration, use the installed `codebase-memory` skill.
