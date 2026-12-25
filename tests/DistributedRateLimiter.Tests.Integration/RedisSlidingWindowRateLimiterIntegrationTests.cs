using FluentAssertions;
using RedisDistributedRateLimiter;
using StackExchange.Redis;
using Xunit;

namespace DistributedRateLimiter.Tests.Integration;

public sealed class RedisSlidingWindowRateLimiterIntegrationTests : IDisposable
{
    private static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("ConnectionStrings__Redis") ?? "localhost:6379";

    private readonly ConnectionMultiplexer _connection;
    private readonly IDatabase _database;
    private readonly string _resourceName = $"integration-test-{Guid.NewGuid():N}";

    public RedisSlidingWindowRateLimiterIntegrationTests()
    {
        _connection = ConnectionMultiplexer.Connect(ConnectionString);
        _database = _connection.GetDatabase();
    }

    [Fact]
    public async Task DuplicateAttemptId_UsesOnlyOnePermit()
    {
        var limiter = new RedisSlidingWindowRateLimiter(_connection);
        var policy = new RateLimitPolicy(
            _resourceName,
            PermitLimit: 2,
            Window: TimeSpan.FromSeconds(30));

        var first = await limiter.AcquireAsync(policy, "attempt-1");
        var duplicate = await limiter.AcquireAsync(policy, "attempt-1");

        first.Should().Be(RateLimitDecision.Allowed);
        duplicate.Should().Be(RateLimitDecision.Allowed);
        (await _database.SortedSetLengthAsync(Key(_resourceName))).Should().Be(1);

        var secondPermit = await limiter.AcquireAsync(policy, "attempt-2");

        secondPermit.Should().Be(RateLimitDecision.Allowed);
        (await _database.SortedSetLengthAsync(Key(_resourceName))).Should().Be(2);

        var overLimit = await limiter.AcquireAsync(policy, "attempt-3");

        overLimit.IsAllowed.Should().BeFalse();
        (await _database.SortedSetLengthAsync(Key(_resourceName))).Should().Be(2);
    }

    [Fact]
    public async Task FiftyFirstDistinctRequestWithinOneSecond_IsDenied()
    {
        var limiter = new RedisSlidingWindowRateLimiter(_connection);
        var policy = new RateLimitPolicy(
            _resourceName,
            PermitLimit: 50,
            Window: TimeSpan.FromSeconds(1));

        for (var attempt = 1; attempt <= 50; attempt++)
        {
            var decision = await limiter.AcquireAsync(policy, $"attempt-{attempt}");

            decision.IsAllowed.Should().BeTrue($"attempt {attempt} is within the limit of 50");
        }

        var denied = await limiter.AcquireAsync(policy, "attempt-51");

        denied.IsAllowed.Should().BeFalse();
        denied.RetryAfter.Should().BeGreaterThan(TimeSpan.Zero);
        denied.RetryAfter.Should().BeLessThanOrEqualTo(TimeSpan.FromSeconds(1));
    }

    public void Dispose()
    {
        _database.KeyDelete(Key(_resourceName));
        _connection.Dispose();
    }

    private static RedisKey Key(string resourceName) =>
        $"rate-limit:{{{resourceName}}}";
}
