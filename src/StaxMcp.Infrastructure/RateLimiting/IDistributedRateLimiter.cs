namespace StaxMcp.Infrastructure.RateLimiting;

/// <summary>
/// Interface for distributed rate limiting operations.
/// </summary>
public interface IDistributedRateLimiter
{
    /// <summary>
    /// Checks if a request is allowed under the rate limit for the given key.
    /// </summary>
    /// <param name="key">Unique identifier for the rate limit (e.g., client ID, IP address).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result containing whether request is allowed and current limit status.</returns>
    Task<RateLimitResult> CheckRateLimitAsync(string key, CancellationToken cancellationToken = default);
}
