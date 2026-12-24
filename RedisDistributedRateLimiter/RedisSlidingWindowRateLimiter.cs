using StackExchange.Redis;

namespace RedisDistributedRateLimiter;

public sealed class RedisSlidingWindowRateLimiter : IDistributedRateLimiter
{
    private readonly IDatabase _database;

    private const string Script = """
        local key = KEYS[1]

        local window = tonumber(ARGV[1])
        local limit = tonumber(ARGV[2])
        local requestId = ARGV[3]

        -- Use Redis server time
        local time = redis.call('TIME')

        local now = tonumber(time[1]) * 1000
                    + math.floor(tonumber(time[2]) / 1000)

        -- Remove expired requests
        redis.call(
            'ZREMRANGEBYSCORE',
            key,
            '-inf',
            now - window
        )

        -- Idempotency check
        if redis.call('ZSCORE', key, requestId) then
            return {1, 0}
        end

        -- Count current requests
        local count = redis.call('ZCARD', key)

        if count < limit then

            redis.call(
                'ZADD',
                key,
                now,
                requestId
            )

            redis.call(
                'PEXPIRE',
                key,
                window * 2
            )

            return {1, 0}
        end

        -- Calculate retry-after
        local oldest = redis.call(
            'ZRANGE',
            key,
            0,
            0,
            'WITHSCORES'
        )

        local retryAfter =
            tonumber(oldest[2]) + window - now

        if retryAfter < 1 then
            retryAfter = 1
        end

        return {0, retryAfter}
        """;

    public RedisSlidingWindowRateLimiter(
        IConnectionMultiplexer connection)
    {
        _database = connection.GetDatabase();
    }

    public async Task<RateLimitDecision> AcquireAsync(
        RateLimitPolicy policy,
        string requestId)
    {
        var redisKey = new RedisKey(
            $"rate-limit:{{{policy.ResourceName}}}");

        var result = await _database.ScriptEvaluateAsync(
            Script,
            [redisKey],
            [
                (long)policy.Window.TotalMilliseconds,
                policy.PermitLimit,
                requestId
            ]);

        var values = (RedisResult[])result;

        var allowed = (long)values[0] == 1;
        var retryAfterMilliseconds = (long)values[1];

        return allowed
            ? RateLimitDecision.Allowed
            : RateLimitDecision.Rejected(TimeSpan.FromMilliseconds(retryAfterMilliseconds));
    }
}
