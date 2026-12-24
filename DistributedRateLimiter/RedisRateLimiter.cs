namespace DistributedRateLimiter;

// public sealed class RedisRateLimiter
// {
//     private readonly IDatabase _database;

//     private const string Script = """
//         local key = KEYS[1]

//         local time = redis.call('TIME')
//         local now = tonumber(time[1]) * 1000
//                     + math.floor(tonumber(time[2]) / 1000)

//         local window = tonumber(ARGV[1])
//         local limit = tonumber(ARGV[2])
//         local requestId = ARGV[3]

//         redis.call(
//             'ZREMRANGEBYSCORE',
//             key,
//             '-inf',
//             now - window
//         )

//         -- Avoid consuming the same attempt twice
//         if redis.call('ZSCORE', key, requestId) then
//             return 1
//         end

//         local count = redis.call('ZCARD', key)

//         if count < limit then
//             redis.call('ZADD', key, now, requestId)
//             redis.call('PEXPIRE', key, window * 2)
//             return 1
//         end

//         return 0
//         """;

//     public RedisRateLimiter(IConnectionMultiplexer connection)
//     {
//         _database = connection.GetDatabase();
//     }

//     public async Task<bool> TryAcquireAsync(
//         string provider,
//         string attemptId,
//         int limit,
//         int windowMilliseconds)
//     {
//         var result = await _database.ScriptEvaluateAsync(
//             Script,
//             [$"rate-limit:{provider}"],
//             [
//                 windowMilliseconds,
//                 limit,
//                 attemptId
//             ]);

//         return (long)result == 1;
//     }
// }
