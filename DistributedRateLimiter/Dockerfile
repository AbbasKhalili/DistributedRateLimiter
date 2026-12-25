# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY DistributedRateLimiter/DistributedRateLimiter.csproj DistributedRateLimiter/
COPY RedisDistributedRateLimiter/RedisDistributedRateLimiter.csproj RedisDistributedRateLimiter/
RUN dotnet restore DistributedRateLimiter/DistributedRateLimiter.csproj

COPY DistributedRateLimiter/ DistributedRateLimiter/
COPY RedisDistributedRateLimiter/ RedisDistributedRateLimiter/
RUN dotnet publish DistributedRateLimiter/DistributedRateLimiter.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Production reads configuration from environment variables only.
# Compose sets ConnectionStrings__Redis and Provider__BaseAddress for the container network.
# The image sets no defaults for them, so the app fails at startup without ConnectionStrings__Redis.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    AllowedHosts=* \
    Logging__LogLevel__Default=Information \
    Logging__LogLevel__Microsoft.AspNetCore=Warning \
    ApiDocumentation__Enabled=false

COPY --from=build /app/publish .

USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "DistributedRateLimiter.dll"]
