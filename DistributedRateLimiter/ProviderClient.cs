using RedisDistributedRateLimiter;

namespace DistributedRateLimiter;

public sealed class ProviderClient
{
    private readonly HttpClient _httpClient;
    private readonly IDistributedRateLimiter _rateLimiter;
    private readonly RateLimitPolicy _policy;
    private readonly ProviderConcurrencyGate _concurrencyGate;

    public ProviderClient(
        HttpClient httpClient,
        IDistributedRateLimiter rateLimiter,
        RateLimitPolicy policy,
        ProviderConcurrencyGate concurrencyGate)
    {
        _httpClient = httpClient;
        _rateLimiter = rateLimiter;
        _policy = policy;
        _concurrencyGate = concurrencyGate;
    }

    public async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        string attemptId,
        CancellationToken cancellationToken)
    {
        // Step 1: Local concurrency control
        await _concurrencyGate.WaitAsync(cancellationToken);

        try
        {
            // Step 2: Global rate limit control
            var decision = await _rateLimiter.AcquireAsync(
                _policy,
                attemptId);

            if (!decision.IsAllowed)
            {
                throw new ProviderRateLimitException(
                    decision.RetryAfter);
            }

            // Step 3: Send request
            return await _httpClient.SendAsync(
                request,
                cancellationToken);
        }
        finally
        {
            // Always release local semaphore
            _concurrencyGate.Release();
        }
    }
}

public sealed class ProviderRateLimitException : Exception
{
    public TimeSpan RetryAfter { get; }

    public ProviderRateLimitException(TimeSpan retryAfter)
        : base("Provider rate limit exceeded.")
    {
        RetryAfter = retryAfter;
    }
}
