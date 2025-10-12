using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace StaxMcp.Infrastructure.RateLimiting;

/// <summary>
/// Health check for rate limiter Redis connectivity.
/// </summary>
public sealed class RateLimitHealthCheck : IHealthCheck
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RateLimitHealthCheck> _logger;

    public RateLimitHealthCheck(
        IConnectionMultiplexer redis,
        ILogger<RateLimitHealthCheck> logger)
    {
        _redis = redis ?? throw new ArgumentNullException(nameof(redis));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var db = _redis.GetDatabase();
            var testKey = "ratelimit:healthcheck";
            
            // Test basic Redis operations
            await db.StringSetAsync(testKey, "healthy", TimeSpan.FromSeconds(10));
            var value = await db.StringGetAsync(testKey);
            await db.KeyDeleteAsync(testKey);

            if (value == "healthy")
            {
                return HealthCheckResult.Healthy("Rate limiter Redis connection is healthy.");
            }

            _logger.LogWarning("Rate limiter health check failed: Redis value mismatch");
            return HealthCheckResult.Degraded("Rate limiter Redis connection is degraded.");
        }
        catch (RedisConnectionException ex)
        {
            _logger.LogError(ex, "Rate limiter health check failed: Redis connection error");
            return HealthCheckResult.Unhealthy(
                "Rate limiter Redis connection is unhealthy.",
                ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Rate limiter health check failed: Unexpected error");
            return HealthCheckResult.Unhealthy(
                "Rate limiter health check encountered an error.",
                ex);
        }
    }
}
