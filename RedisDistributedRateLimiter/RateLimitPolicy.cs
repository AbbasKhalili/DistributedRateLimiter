namespace RedisDistributedRateLimiter;

public sealed record RateLimitPolicy(
    string ResourceName,
    int PermitLimit,
    TimeSpan Window);
