# Distributed Rate Limiter

This .NET 10 solution demonstrates how multiple API instances can share one outbound request budget. Each instance allows **10 concurrent operations** and all instances using the same Redis database and provider key share **50 distinct attempts per rolling second**.

The public route is `GET /get-orders`. It currently returns five simulated weather forecasts from `Oms`. There is no order store or real insurance integration. The limiter protects calls to the provider, so requests sent directly to `Oms` bypass it.

## Run locally

Use the .NET 10 SDK and Redis. Run the PowerShell commands from the directory containing [DistributedRateLimiter.slnx](DistributedRateLimiter.slnx).

### 1. Build and start Redis

```powershell
dotnet build DistributedRateLimiter.slnx
docker run --rm -d --name drl-redis -p 127.0.0.1:6379:6379 redis:7-alpine
```

The build restores both projects. Docker is optional. To use an existing development Redis instance, skip the Docker command and adjust the connection string below. Use an isolated database for burst tests because every limiter instance uses the same key.

### 2. Start the provider and limiter

In one terminal, start the provider on port 5153.

```powershell
dotnet run --project Oms --launch-profile http
```

In a second terminal, start the limiter on port 5065.

```powershell
dotnet run --project DistributedRateLimiter --launch-profile http
```

The `http` launch profile sets the environment to Development. In Development, each API reads configuration from its `appsettings` files only. Environment variables are ignored. [The development settings](DistributedRateLimiter/appsettings.Development.json) set `ConnectionStrings:Redis` to `localhost:6379`, which matches the Docker command above.

In other environments, such as Staging or Production, each API reads configuration from environment variables only and does not load the `appsettings` files. Use the `Section__Key` form, for example `ConnectionStrings__Redis` for the Redis connection string. Keep credentials out of source control.

### 3. Explore the APIs in Scalar

With the HTTP profiles running, open a reference below. Select an operation to see its response type, copy a JavaScript `fetch` example or send a test request.

| Service | Scalar reference | OpenAPI document | Operation |
| --- | --- | --- | --- |
| DistributedRateLimiter | [Open Scalar](http://localhost:5065/scalar/) | [v1 JSON](http://localhost:5065/openapi/v1.json) | `GET /get-orders` |
| Oms | [Open Scalar](http://localhost:5153/scalar/) | [v1 JSON](http://localhost:5153/openapi/v1.json) | `GET /weatherforecast` |

Both projects enable Scalar and OpenAPI by default in Development only. To share the reference with frontend developers, set `ApiDocumentation__Enabled=true` on each service in a shared environment, restart the services and share each service's `/scalar/` URL using its reachable host. Anyone with network access can view the docs and try requests. Set the variable to `false` to disable both documentation routes.

### 4. Check both endpoints from PowerShell

```powershell
Invoke-RestMethod http://localhost:5153/weatherforecast
Invoke-RestMethod http://localhost:5065/get-orders
```

Both calls should return five records with `date`, `temperatureC`, `summary` and `temperatureF`. Values vary between calls. Use `curl.exe -i http://localhost:5065/get-orders` to see the response headers.

Stop each API with Ctrl+C. If you started the disposable container, run `docker stop drl-redis` to remove it.

## Run with Docker Compose

Each project has a `Dockerfile` based on the .NET 10 SDK and ASP.NET images and a `docker-compose.yml`. The images run in Production, so the services read configuration from environment variables only. Run the commands from the repository root.

The limiter stack starts Redis, Oms and the limiter:

```powershell
docker compose -f DistributedRateLimiter/docker-compose.yml up -d --build
Invoke-RestMethod http://localhost:5065/get-orders
docker compose -f DistributedRateLimiter/docker-compose.yml down
```

The limiter container gets `ConnectionStrings__Redis=redis:6379` and `Provider__BaseAddress=http://oms:8080` to reach the other containers. It also gets `ApiDocumentation__Enabled=true`, so Scalar is at `http://localhost:5065/scalar/`.

Oms does not need Redis. Start its stack with:

```powershell
docker compose -f Oms/docker-compose.yml up -d --build
Invoke-RestMethod http://localhost:5153/weatherforecast
docker compose -f Oms/docker-compose.yml down
```

| Environment variable | Service | Default in Dockerfile | Purpose |
| --- | --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | Both | `Production` | Selects environment variables as the config source. |
| `ASPNETCORE_HTTP_PORTS` | Both | `8080` | Container HTTP port. |
| `AllowedHosts` | Both | `*` | Accepted host headers. |
| `Logging__LogLevel__Default` | Both | `Information` | Default log level. |
| `Logging__LogLevel__Microsoft.AspNetCore` | Both | `Warning` | ASP.NET Core log level. |
| `ApiDocumentation__Enabled` | Both | `false` | Enables `/scalar/` and `/openapi/v1.json`. Compose sets `true`. |
| `ConnectionStrings__Redis` | Limiter | No default | Redis connection string. Compose sets `redis:6379`. Startup fails if it is missing. |
| `Provider__BaseAddress` | Limiter | No default | Base URL of the Oms provider. Compose sets `http://oms:8080`. The app falls back to `http://localhost:5153` when unset. |

## How a request moves through the solution

```mermaid
flowchart TD
    A["GET /get-orders"] --> B["OrderService creates an attempt ID"]
    B --> C["Wait for one of 10 local slots"]
    C --> D{"Redis grants a permit?"}
    D -->|Yes| E["Oms GET /weatherforecast"]
    D -->|No| F["Throw ProviderRateLimitExceededException"]
    E --> G["Release local slot in finally"]
    F --> G
    G --> H["Return response body or propagate error"]
```

| Component | Responsibility |
| --- | --- |
| [Limiter startup](DistributedRateLimiter/Program.cs) | Registers a shared Redis connection, limiter and concurrency gate. Configures the typed HTTP client for `http://localhost:5153` with a 10-second timeout. |
| [OrderService](DistributedRateLimiter/OrderService.cs) | Creates a GUID for each outbound attempt, checks the provider status and reads the response as a string. |
| [ProviderClient](DistributedRateLimiter/ProviderService.cs) | Sets the provider name and rate policy. Acquires the local slot before checking Redis and releases it even when Redis or HTTP fails. |
| [ProviderConcurrencyGate](DistributedRateLimiter/ProviderConcurrencyGate.cs) | Uses a process-wide `SemaphoreSlim`. Extra calls wait for a slot. Two processes can hold 20 slots in total. |
| [RedisRateLimiter](DistributedRateLimiter/RedisRateLimiter.cs) | Runs an atomic Lua script through StackExchange.Redis 3.6.0 to decide whether an attempt can proceed. |
| [Oms](Oms/Program.cs) | Generates the forecast array and serves an OpenAPI document in Development. |

## How Redis counts attempts

The sorted set `rate-limit:insurance-provider` stores attempt IDs as members and Redis timestamps in milliseconds as scores. Every instance must use the same database, key and policy to enforce one consistent limit.

1. Read Redis server time and remove scores at or before `now - 1000 ms`.
2. Allow an ID already in the window without adding a member or extending its timestamp.
3. Deny a new ID if 50 members remain. Otherwise, insert it and set the key to expire after 2 seconds of inactivity since the last insertion.

The script makes pruning, counting and insertion atomic. The two-second expiry cleans up idle keys. The one-second cutoff determines eligibility. A burst can consume all 50 permits immediately.

An admitted attempt counts even if the provider later fails. Reusing an ID prevents double counting within the window, but it can still trigger another HTTP call. Each new `/get-orders` request creates a fresh ID.

## Verification results

The solution rebuilt with zero warnings and zero errors using cached dependencies. These checks used two limiter processes on ports 5065 and 5066, one Oms process and an isolated Redis 7 container. The solution has no automated test project.

| Check | Observed result |
| --- | --- |
| Successful request | Oms returned HTTP 200 with `application/json`. The limiter returned HTTP 200 with the JSON body labeled `text/plain`. |
| 60 requests split evenly across both processes in 88 ms | 50 succeeded and 10 returned HTTP 500. A request 1.2 seconds later succeeded. |
| Lua script with a test limit of two | IDs `A, B, A, C` produced allow, allow, allow, deny. The set contained two members. |
| Window and key expiry | After 1.1 seconds, C succeeded and was the only member. After another 2.1 seconds idle, the key was gone. |
| API documentation | Both services returned 200 for `/scalar/` and `/openapi/v1.json` in Development and when enabled in Staging. Both returned 404 in Production by default. |

## Findings and recommended changes

- **Rate-limit response.** A denied permit returns HTTP 429 with a `Retry-After` header in whole seconds, rounded up from the `RetryAfter` value, and a JSON body with `error` and `retryAfterSeconds`. Redis errors still return HTTP 500 and prevent the provider call.
- **Waiting and cancellation.** The route passes `CancellationToken.None`. The HTTP timeout excludes semaphore and Redis waits. Pass the request cancellation token through the call chain and bound the queue wait.
- **API contract.** Return the appropriate JSON content type. Update [the limiter request example](DistributedRateLimiter/DistributedRateLimiter.http) to use `/get-orders`. Its current `/weatherforecast` path returns 404.
- **Load testing.** Oms calls `Task.Delay(1000)` without awaiting it. Await the delay to simulate a slow provider. Add automated checks for concurrent admission, expiry, cancellation and slot release after failures.
- **Deployment.** The provider base URL is configurable with `Provider:BaseAddress` (`Provider__BaseAddress` as an env var), but the rate-limit policy and concurrency limit are hard-coded. Move the limits into validated configuration before tuning them per environment.
