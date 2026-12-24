namespace DistributedRateLimiter;

public sealed class ProviderConcurrencyGate : IDisposable
{
    private readonly SemaphoreSlim _semaphore;

    public ProviderConcurrencyGate(int maxConcurrency)
    {
        _semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    public Task WaitAsync(CancellationToken cancellationToken)
    {
        return _semaphore.WaitAsync(cancellationToken);
    }

    public void Release()
    {
        _semaphore.Release();
    }

    public void Dispose()
    {
        _semaphore.Dispose();
    }
}
