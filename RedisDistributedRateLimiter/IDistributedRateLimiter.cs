namespace RedisDistributedRateLimiter;

public interface IDistributedRateLimiter
{
    Task<RateLimitDecision> AcquireAsync(RateLimitPolicy policy, string requestId);
}
