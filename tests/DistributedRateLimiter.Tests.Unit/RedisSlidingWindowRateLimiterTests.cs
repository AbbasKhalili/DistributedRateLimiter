using FluentAssertions;
using NSubstitute;
using RedisDistributedRateLimiter;
using StackExchange.Redis;
using Xunit;

namespace DistributedRateLimiter.Tests.Unit;

public class RedisSlidingWindowRateLimiterTests
{
    private static readonly RateLimitPolicy Policy = new(
        ResourceName: "order-provider",
        PermitLimit: 5,
        Window: TimeSpan.FromSeconds(1));

    private readonly IDatabase _database = Substitute.For<IDatabase>();
    private readonly RedisSlidingWindowRateLimiter _limiter;

    public RedisSlidingWindowRateLimiterTests()
    {
        var connection = Substitute.For<IConnectionMultiplexer>();
        connection.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(_database);
        _limiter = new RedisSlidingWindowRateLimiter(connection);
    }

    [Fact]
    public async Task AcquireAsync_WhenScriptAllowsRequest_ReturnsAllowed()
    {
        SetupScriptResult(allowed: 1, retryAfterMilliseconds: 0);

        var decision = await _limiter.AcquireAsync(Policy, "attempt-1");

        decision.IsAllowed.Should().BeTrue();
        decision.RetryAfter.Should().Be(TimeSpan.Zero);
        decision.Should().Be(RateLimitDecision.Allowed);
    }

    [Fact]
    public async Task AcquireAsync_WhenScriptDeniesRequest_ReturnsRejectedWithRetryAfter()
    {
        SetupScriptResult(allowed: 0, retryAfterMilliseconds: 250);

        var decision = await _limiter.AcquireAsync(Policy, "attempt-1");

        decision.IsAllowed.Should().BeFalse();
        decision.RetryAfter.Should().Be(TimeSpan.FromMilliseconds(250));
        decision.Should().Be(RateLimitDecision.Rejected(TimeSpan.FromMilliseconds(250)));
    }

    [Fact]
    public async Task AcquireAsync_WhenScriptDeniesWithLargeRetryAfter_ConvertsMilliseconds()
    {
        SetupScriptResult(allowed: 0, retryAfterMilliseconds: 1500);

        var decision = await _limiter.AcquireAsync(Policy, "attempt-1");

        decision.IsAllowed.Should().BeFalse();
        decision.RetryAfter.Should().Be(TimeSpan.FromMilliseconds(1500));
    }

    [Fact]
    public async Task AcquireAsync_ReturnsAllowedAndRejectedInOrderFromScript()
    {
        _database.ScriptEvaluateAsync(
                Arg.Any<string>(),
                Arg.Any<RedisKey[]>(),
                Arg.Any<RedisValue[]>(),
                Arg.Any<CommandFlags>())
            .Returns(
                RedisResult.Create([(RedisValue)1L, (RedisValue)0L]),
                RedisResult.Create([(RedisValue)0L, (RedisValue)50L]));

        var first = await _limiter.AcquireAsync(Policy, "attempt-1");
        var second = await _limiter.AcquireAsync(Policy, "attempt-2");

        first.Should().Be(RateLimitDecision.Allowed);
        second.Should().Be(RateLimitDecision.Rejected(TimeSpan.FromMilliseconds(50)));
    }

    [Fact]
    public async Task AcquireAsync_WithDuplicateAttemptId_SendsSameRequestIdEachTime()
    {
        SetupScriptResult(allowed: 1, retryAfterMilliseconds: 0);

        var first = await _limiter.AcquireAsync(Policy, "attempt-1");
        var second = await _limiter.AcquireAsync(Policy, "attempt-1");

        first.Should().Be(RateLimitDecision.Allowed);
        second.Should().Be(RateLimitDecision.Allowed);
        await _database.Received(2).ScriptEvaluateAsync(
            Arg.Any<string>(),
            Arg.Any<RedisKey[]>(),
            Arg.Is<RedisValue[]>(values => (string)values[2]! == "attempt-1"),
            CommandFlags.None);
    }

    [Fact]
    public async Task AcquireAsync_SendsResourceKeyPolicyValuesAndRequestIdToScript()
    {
        SetupScriptResult(allowed: 1, retryAfterMilliseconds: 0);

        await _limiter.AcquireAsync(Policy, "attempt-1");

        await _database.Received(1).ScriptEvaluateAsync(
            Arg.Is<string>(script => script.Contains("ZREMRANGEBYSCORE", StringComparison.Ordinal)),
            Arg.Is<RedisKey[]>(keys =>
                keys.Length == 1 &&
                (string)keys[0]! == "rate-limit:{order-provider}"),
            Arg.Is<RedisValue[]>(values =>
                values.Length == 3 &&
                (long)values[0] == 1000 &&
                (int)values[1] == 5 &&
                (string)values[2]! == "attempt-1"),
            CommandFlags.None);
    }

    private void SetupScriptResult(long allowed, long retryAfterMilliseconds)
    {
        _database.ScriptEvaluateAsync(
                Arg.Any<string>(),
                Arg.Any<RedisKey[]>(),
                Arg.Any<RedisValue[]>(),
                Arg.Any<CommandFlags>())
            .Returns(RedisResult.Create([(RedisValue)allowed, (RedisValue)retryAfterMilliseconds]));
    }
}
