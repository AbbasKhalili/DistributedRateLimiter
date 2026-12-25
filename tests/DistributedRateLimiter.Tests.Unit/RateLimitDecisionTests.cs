using FluentAssertions;
using RedisDistributedRateLimiter;
using Xunit;

namespace DistributedRateLimiter.Tests.Unit;

public class RateLimitDecisionTests
{
    [Fact]
    public void Allowed_IsAllowedIsTrue()
    {
        var decision = RateLimitDecision.Allowed;

        decision.IsAllowed.Should().BeTrue();
    }

    [Fact]
    public void Allowed_RetryAfterIsZero()
    {
        var decision = RateLimitDecision.Allowed;

        decision.RetryAfter.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Allowed_EqualsDecisionWithTrueAndZeroRetryAfter()
    {
        var expected = new RateLimitDecision(true, TimeSpan.Zero);

        RateLimitDecision.Allowed.Should().Be(expected);
    }

    [Fact]
    public void Rejected_IsAllowedIsFalse()
    {
        var decision = RateLimitDecision.Rejected(TimeSpan.FromSeconds(2));

        decision.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void Rejected_RetryAfterIsTheGivenValue()
    {
        var retryAfter = TimeSpan.FromMilliseconds(250);

        var decision = RateLimitDecision.Rejected(retryAfter);

        decision.RetryAfter.Should().Be(retryAfter);
    }

    [Fact]
    public void Rejected_EqualsDecisionWithFalseAndSameRetryAfter()
    {
        var retryAfter = TimeSpan.FromSeconds(2);
        var expected = new RateLimitDecision(false, retryAfter);

        RateLimitDecision.Rejected(retryAfter).Should().Be(expected);
    }

    [Fact]
    public void Rejected_EqualsRejectedWithSameRetryAfter()
    {
        var retryAfter = TimeSpan.FromSeconds(2);

        RateLimitDecision.Rejected(retryAfter).Should().Be(RateLimitDecision.Rejected(retryAfter));
    }

    [Fact]
    public void Rejected_NotEqualsRejectedWithDifferentRetryAfter()
    {
        RateLimitDecision.Rejected(TimeSpan.FromSeconds(1))
            .Should().NotBe(RateLimitDecision.Rejected(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void Rejected_NotEqualsAllowed()
    {
        RateLimitDecision.Allowed.Should().NotBe(RateLimitDecision.Rejected(TimeSpan.Zero));
    }
}
