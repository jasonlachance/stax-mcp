namespace StaxMcp.Infrastructure.RateLimiting;

/// <summary>
/// Configuration options for rate limiting.
/// </summary>
public sealed class RateLimitingOptions
{
    /// <summary>
    /// Maximum number of requests allowed per minute. Default: 90.
    /// </summary>
    public int RequestsPerMinute { get; set; } = 90;

    /// <summary>
    /// Number of time segments to divide the minute into for sliding window. Default: 6 (15 seconds each).
    /// </summary>
    public int SegmentCount { get; set; } = 6;

    /// <summary>
    /// Duration of each segment in the sliding window.
    /// </summary>
    public TimeSpan SegmentDuration => TimeSpan.FromSeconds(60.0 / SegmentCount);

    /// <summary>
    /// Prefix for Redis keys. Default: "ratelimit".
    /// </summary>
    public string RedisKeyPrefix { get; set; } = "ratelimit";

    /// <summary>
    /// Whether rate limiting is enabled. Default: true.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
