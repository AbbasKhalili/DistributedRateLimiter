using System.Net;

using FluentAssertions;

using Microsoft.AspNetCore.Http;

using Xunit;

namespace DistributedRateLimiter.Tests.Unit;

public class ProviderRateLimitExceptionHandlerTests
{
    private readonly ProviderRateLimitExceptionHandler _handler = new();

    [Fact]
    public async Task TryHandleAsync_WhenProviderRateLimitExceeded_Sets429AndRetryAfter()
    {
        var context = CreateContext();

        var handled = await _handler.TryHandleAsync(
            context,
            new ProviderRateLimitException(TimeSpan.FromMilliseconds(250)),
            CancellationToken.None);

        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be((int)HttpStatusCode.TooManyRequests);
        context.Response.Headers.RetryAfter.ToString().Should().Be("1");
    }

    [Fact]
    public async Task TryHandleAsync_WithWholeSeconds_SetsRetryAfterFromRetryAfterValue()
    {
        var context = CreateContext();

        var handled = await _handler.TryHandleAsync(
            context,
            new ProviderRateLimitException(TimeSpan.FromSeconds(2)),
            CancellationToken.None);

        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be((int)HttpStatusCode.TooManyRequests);
        context.Response.Headers.RetryAfter.ToString().Should().Be("2");
    }

    [Fact]
    public async Task TryHandleAsync_WithOtherException_ReturnsFalseAndLeavesResponseUnchanged()
    {
        var context = CreateContext();

        var handled = await _handler.TryHandleAsync(
            context,
            new InvalidOperationException("boom"),
            CancellationToken.None);

        handled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.Response.Headers.RetryAfter.ToString().Should().BeEmpty();
    }

    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        return context;
    }
}
