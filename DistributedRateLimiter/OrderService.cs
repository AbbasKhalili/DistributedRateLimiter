namespace DistributedRateLimiter;

public sealed class OrderService
{
    private readonly ProviderClient _providerClient;

    public OrderService(ProviderClient providerClient)
    {
        _providerClient = providerClient;
    }

    public async Task<string> ProcessOrderAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/weatherforecast");

        // Unique ID for this outbound attempt
        var attemptId = Guid.NewGuid().ToString("N");

        using var response = await _providerClient.SendAsync(
            request,
            attemptId,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }
}
