namespace StaxMcp.Infrastructure.RateLimiting;

/// <summary>
/// Result of a rate limit check operation.
/// </summary>
public sealed class RateLimitResult
{
    /// <summary>
    /// Whether the request is allowed (true) or rate limited (false).
    /// </summary>
    public bool IsAllowed { get; init; }

    /// <summary>
    /// Maximum number of requests allowed in the window.
    /// </summary>
    public int Limit { get; init; }

    /// <summary>
    /// Number of requests remaining in the current window.
    /// </summary>
    public int Remaining { get; init; }

    /// <summary>
    /// UTC timestamp when the rate limit window resets.
    /// </summary>
    public DateTime ResetAt { get; init; }

    /// <summary>
    /// Seconds until the rate limit window resets (for Retry-After header).
    /// </summary>
    public int RetryAfterSeconds => Math.Max(0, (int)(ResetAt - DateTime.UtcNow).TotalSeconds);
}
