using System.Net;
using FluentAssertions;
using NSubstitute;
using RedisDistributedRateLimiter;
using Xunit;

namespace DistributedRateLimiter.Tests.Unit;

public class ProviderClientTests
{
    private static readonly RateLimitPolicy Policy = new(
        ResourceName: "order-provider",
        PermitLimit: 50,
        Window: TimeSpan.FromSeconds(1));

    private readonly IDistributedRateLimiter _rateLimiter = Substitute.For<IDistributedRateLimiter>();

    [Fact]
    public async Task SendAsync_WhenAllowed_ReturnsProviderResponseAndSendsAttemptIdToRateLimiter()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK);
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var httpClient = new HttpClient(handler);
        using var gate = new ProviderConcurrencyGate(1);
        _rateLimiter.AcquireAsync(Policy, "attempt-1").Returns(RateLimitDecision.Allowed);
        var client = new ProviderClient(httpClient, _rateLimiter, Policy, gate);

        var result = await client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "http://provider/orders"),
            "attempt-1",
            CancellationToken.None);

        result.Should().BeSameAs(response);
        await _rateLimiter.Received(1).AcquireAsync(Policy, "attempt-1");
        await AssertSlotReleasedAsync(gate);
    }

    [Fact]
    public async Task SendAsync_WhenRateLimited_ThrowsProviderRateLimitExceptionAndReleasesSlot()
    {
        var retryAfter = TimeSpan.FromMilliseconds(250);
        _rateLimiter.AcquireAsync(Policy, "attempt-1")
            .Returns(RateLimitDecision.Rejected(retryAfter));
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("HTTP must not be called"));
        using var httpClient = new HttpClient(handler);
        using var gate = new ProviderConcurrencyGate(1);
        var client = new ProviderClient(httpClient, _rateLimiter, Policy, gate);

        var act = () => client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "http://provider/orders"),
            "attempt-1",
            CancellationToken.None);

        var exception = await FluentActions.Awaiting(act)
            .Should().ThrowAsync<ProviderRateLimitException>();

        exception.Which.RetryAfter.Should().Be(retryAfter);
        await AssertSlotReleasedAsync(gate);
    }

    [Fact]
    public async Task SendAsync_WhenHttpClientThrows_PropagatesExceptionAndReleasesSlot()
    {
        _rateLimiter.AcquireAsync(Arg.Any<RateLimitPolicy>(), Arg.Any<string>())
            .Returns(RateLimitDecision.Allowed);
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("provider unavailable"));
        using var httpClient = new HttpClient(handler);
        using var gate = new ProviderConcurrencyGate(1);
        var client = new ProviderClient(httpClient, _rateLimiter, Policy, gate);

        var act = () => client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "http://provider/orders"),
            "attempt-1",
            CancellationToken.None);

        await FluentActions.Awaiting(act)
            .Should().ThrowAsync<HttpRequestException>()
            .WithMessage("provider unavailable");

        await AssertSlotReleasedAsync(gate);
    }

    [Fact]
    public async Task SendAsync_WhenCanceledDuringHttpSend_ThrowsAndReleasesSlot()
    {
        _rateLimiter.AcquireAsync(Arg.Any<RateLimitPolicy>(), Arg.Any<string>())
            .Returns(RateLimitDecision.Allowed);
        var sendStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new StubHttpMessageHandler(async (_, cancellationToken) =>
        {
            sendStarted.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var httpClient = new HttpClient(handler);
        using var gate = new ProviderConcurrencyGate(1);
        var client = new ProviderClient(httpClient, _rateLimiter, Policy, gate);
        using var cts = new CancellationTokenSource();

        var task = client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "http://provider/orders"),
            "attempt-1",
            cts.Token);

        await sendStarted.Task;

        cts.Cancel();

        await FluentActions.Awaiting(() => task)
            .Should().ThrowAsync<OperationCanceledException>();

        await AssertSlotReleasedAsync(gate);
    }

    [Fact]
    public async Task SendAsync_WhenCanceledWhileWaitingForSlot_ThrowsAndDoesNotCallRateLimiter()
    {
        _rateLimiter.AcquireAsync(Arg.Any<RateLimitPolicy>(), Arg.Any<string>())
            .Returns(RateLimitDecision.Allowed);
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("HTTP must not be called"));
        using var httpClient = new HttpClient(handler);
        using var gate = new ProviderConcurrencyGate(1);
        var client = new ProviderClient(httpClient, _rateLimiter, Policy, gate);
        using var slotCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        await gate.WaitAsync(slotCts.Token);

        using var cts = new CancellationTokenSource();

        var task = client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "http://provider/orders"),
            "attempt-1",
            cts.Token);

        task.IsCompleted.Should().BeFalse();

        cts.Cancel();

        await FluentActions.Awaiting(() => task)
            .Should().ThrowAsync<OperationCanceledException>();

        await _rateLimiter.DidNotReceive()
            .AcquireAsync(Arg.Any<RateLimitPolicy>(), Arg.Any<string>());

        gate.Release();
        await AssertSlotReleasedAsync(gate);
    }

    private static async Task AssertSlotReleasedAsync(ProviderConcurrencyGate gate)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));

        await gate.WaitAsync(cts.Token);
        gate.Release();
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;

        public StubHttpMessageHandler(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        {
            _send = send;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            _send(request, cancellationToken);
    }
}
