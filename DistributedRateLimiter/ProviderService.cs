namespace DistributedRateLimiter;

public sealed class ProviderClient
{
    private readonly HttpClient _httpClient;
    private readonly RedisRateLimiter _rateLimiter;
    private readonly ProviderConcurrencyGate _concurrencyGate;

    private const string ProviderName = "insurance-provider";
    private const int RateLimit = 50;
    private const int WindowMilliseconds = 1000;

    public ProviderClient(
        HttpClient httpClient,
        RedisRateLimiter rateLimiter,
        ProviderConcurrencyGate concurrencyGate)
    {
        _httpClient = httpClient;
        _rateLimiter = rateLimiter;
        _concurrencyGate = concurrencyGate;
    }

    public async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        string attemptId,
        CancellationToken cancellationToken = default)
    {
        // 1. Acquire local concurrency slot
        await _concurrencyGate.WaitAsync(cancellationToken);

        try
        {
            // 2. Acquire global rate-limit permit
            var allowed = await _rateLimiter.TryAcquireAsync(
                provider: ProviderName,
                attemptId: attemptId,
                limit: RateLimit,
                windowMilliseconds: WindowMilliseconds);

            if (!allowed)
            {
                throw new ProviderRateLimitExceededException(
                    $"Rate limit exceeded for {ProviderName}.");
            }

            // 3. Send request to provider
            return await _httpClient.SendAsync(
                request,
                cancellationToken);
        }
        finally
        {
            // 4. Always release local concurrency slot
            _concurrencyGate.Release();
        }
    }
}

[Serializable]
internal class ProviderRateLimitExceededException : Exception
{

    public ProviderRateLimitExceededException(string? message) : base(message)
    {
    }

    public ProviderRateLimitExceededException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
