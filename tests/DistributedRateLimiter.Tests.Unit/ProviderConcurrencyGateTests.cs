using FluentAssertions;
using Xunit;

namespace DistributedRateLimiter.Tests.Unit;

public class ProviderConcurrencyGateTests
{
    [Fact]
    public async Task WaitAsync_AllowsUpToMaxConcurrency()
    {
        using var gate = new ProviderConcurrencyGate(2);

        await gate.WaitAsync(TimeoutToken());
        await gate.WaitAsync(TimeoutToken());

        using var waitCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await FluentActions.Awaiting(() => gate.WaitAsync(waitCts.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Release_MakesSlotAvailableAgain()
    {
        using var gate = new ProviderConcurrencyGate(1);

        await gate.WaitAsync(TimeoutToken());
        gate.Release();

        await gate.WaitAsync(TimeoutToken());
    }

    [Fact]
    public async Task WaitAsync_WhenWaitingForSlot_CompletesAfterRelease()
    {
        using var gate = new ProviderConcurrencyGate(1);

        await gate.WaitAsync(TimeoutToken());
        var waiter = gate.WaitAsync(TimeoutToken());

        waiter.IsCompleted.Should().BeFalse();

        gate.Release();
        await waiter;
    }

    [Fact]
    public async Task WaitAsync_WithCanceledToken_ThrowsAndKeepsSlotFree()
    {
        using var gate = new ProviderConcurrencyGate(1);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        await FluentActions.Awaiting(() => gate.WaitAsync(canceled.Token))
            .Should().ThrowAsync<OperationCanceledException>();

        await gate.WaitAsync(TimeoutToken());
    }

    [Fact]
    public async Task WaitAsync_CanceledWhileWaiting_ThrowsAndLeavesSlotWithFirstWaiter()
    {
        using var gate = new ProviderConcurrencyGate(1);

        await gate.WaitAsync(TimeoutToken());

        using var waitCts = new CancellationTokenSource();
        var waiting = gate.WaitAsync(waitCts.Token);

        waiting.IsCompleted.Should().BeFalse();

        waitCts.Cancel();

        await FluentActions.Awaiting(() => waiting)
            .Should().ThrowAsync<OperationCanceledException>();

        using var blockedCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await FluentActions.Awaiting(() => gate.WaitAsync(blockedCts.Token))
            .Should().ThrowAsync<OperationCanceledException>();

        gate.Release();

        await gate.WaitAsync(TimeoutToken());
    }

    private static CancellationToken TimeoutToken() =>
        new CancellationTokenSource(TimeSpan.FromSeconds(2)).Token;
}
