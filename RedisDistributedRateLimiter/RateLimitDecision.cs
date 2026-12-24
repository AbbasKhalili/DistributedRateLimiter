namespace RedisDistributedRateLimiter;

public sealed record RateLimitDecision(
    bool IsAllowed,
    TimeSpan RetryAfter)
{
    public static RateLimitDecision Allowed =>
        new(true, TimeSpan.Zero);

    public static RateLimitDecision Rejected(
        TimeSpan retryAfter) =>
        new(false, retryAfter);
}
