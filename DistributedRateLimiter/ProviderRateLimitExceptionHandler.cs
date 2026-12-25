using System.Globalization;

using Microsoft.AspNetCore.Diagnostics;

namespace DistributedRateLimiter;

public sealed class ProviderRateLimitExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not ProviderRateLimitException rateLimitException)
        {
            return false;
        }

        // Retry-After uses whole seconds, rounded up so a short wait still asks for at least one second.
        var retryAfterSeconds = Math.Max(
            0,
            (int)Math.Ceiling(rateLimitException.RetryAfter.TotalSeconds));

        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        httpContext.Response.Headers.RetryAfter =
            retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        await httpContext.Response.WriteAsJsonAsync(
            new { error = exception.Message, retryAfterSeconds },
            cancellationToken);

        return true;
    }
}
