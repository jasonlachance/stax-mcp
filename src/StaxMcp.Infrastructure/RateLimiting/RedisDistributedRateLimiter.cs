using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace StaxMcp.Infrastructure.RateLimiting;

/// <summary>
/// Redis-based distributed rate limiter using sliding window algorithm.
/// </summary>
public sealed class RedisDistributedRateLimiter : IDistributedRateLimiter
{
    private readonly IConnectionMultiplexer _redis;
    private readonly RateLimitingOptions _options;
    private readonly ILogger<RedisDistributedRateLimiter> _logger;

    public RedisDistributedRateLimiter(
        IConnectionMultiplexer redis,
        IOptions<RateLimitingOptions> options,
        ILogger<RedisDistributedRateLimiter> logger)
    {
        _redis = redis ?? throw new ArgumentNullException(nameof(redis));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<RateLimitResult> CheckRateLimitAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Rate limit key cannot be null or whitespace.", nameof(key));
        }

        if (!_options.Enabled)
        {
            return new RateLimitResult
            {
                IsAllowed = true,
                Limit = _options.RequestsPerMinute,
                Remaining = _options.RequestsPerMinute,
                ResetAt = DateTime.UtcNow.AddMinutes(1)
            };
        }

        try
        {
            var db = _redis.GetDatabase();
            var redisKey = $"{_options.RedisKeyPrefix}:{key}";
            var now = DateTimeOffset.UtcNow;
            var nowScore = now.ToUnixTimeMilliseconds();
            
            // Calculate window start (60 seconds ago)
            var windowStart = now.AddSeconds(-60);
            var windowStartScore = windowStart.ToUnixTimeMilliseconds();

            // Use transaction for atomic operations
            var transaction = db.CreateTransaction();

            // Remove old entries outside the sliding window
            var removeTask = transaction.SortedSetRemoveRangeByScoreAsync(
                redisKey,
                double.NegativeInfinity,
                windowStartScore,
                Exclude.None);

            // Add current request timestamp
            var addTask = transaction.SortedSetAddAsync(redisKey, nowScore.ToString(), nowScore);

            // Get count of requests in current window
            var countTask = transaction.SortedSetLengthAsync(redisKey);

            // Set expiration (cleanup old keys)
            var expireTask = transaction.KeyExpireAsync(redisKey, TimeSpan.FromSeconds(120));

            // Execute transaction
            var executed = await transaction.ExecuteAsync();

            if (!executed)
            {
                _logger.LogWarning("Rate limit transaction failed for key: {Key}", key);
                // On transaction failure, allow request (fail open)
                return new RateLimitResult
                {
                    IsAllowed = true,
                    Limit = _options.RequestsPerMinute,
                    Remaining = _options.RequestsPerMinute,
                    ResetAt = CalculateResetTime(now)
                };
            }

            // Get result (count includes the request we just added)
            var requestCount = await countTask;

            var isAllowed = requestCount <= _options.RequestsPerMinute;
            var remaining = Math.Max(0, _options.RequestsPerMinute - (int)requestCount);

            _logger.LogDebug(
                "Rate limit check for {Key}: {Count}/{Limit}, Allowed: {IsAllowed}",
                key, requestCount, _options.RequestsPerMinute, isAllowed);

            return new RateLimitResult
            {
                IsAllowed = isAllowed,
                Limit = _options.RequestsPerMinute,
                Remaining = remaining,
                ResetAt = CalculateResetTime(now)
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking rate limit for key: {Key}", key);
            
            // On error, allow request (fail open) to prevent service disruption
            return new RateLimitResult
            {
                IsAllowed = true,
                Limit = _options.RequestsPerMinute,
                Remaining = _options.RequestsPerMinute,
                ResetAt = DateTime.UtcNow.AddMinutes(1)
            };
        }
    }

    private DateTime CalculateResetTime(DateTimeOffset now)
    {
        // Reset time is the start of next segment
        var segmentDuration = _options.SegmentDuration;
        var elapsed = now.TimeOfDay.TotalSeconds % segmentDuration.TotalSeconds;
        var secondsUntilReset = segmentDuration.TotalSeconds - elapsed;
        
        return now.AddSeconds(secondsUntilReset).UtcDateTime;
    }
}
