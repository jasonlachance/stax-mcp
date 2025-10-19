using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace StaxMcp.Api.HealthChecks;

/// <summary>
/// Health check for Redis using the configured IConnectionMultiplexer.
/// This ensures managed identity authentication is used for the health check.
/// </summary>
public class RedisHealthCheck : IHealthCheck
{
    private readonly IConnectionMultiplexer _connectionMultiplexer;
    private readonly ILogger<RedisHealthCheck> _logger;

    public RedisHealthCheck(IConnectionMultiplexer connectionMultiplexer, ILogger<RedisHealthCheck> logger)
    {
        _connectionMultiplexer = connectionMultiplexer ?? throw new ArgumentNullException(nameof(connectionMultiplexer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            // Try to ping Redis to verify connection with managed identity
            var db = _connectionMultiplexer.GetDatabase();
            var pingResult = await db.PingAsync();

            _logger.LogDebug("Redis health check successful. Ping latency: {Latency}ms", pingResult.TotalMilliseconds);

            return HealthCheckResult.Healthy($"Redis connection is healthy (ping: {pingResult.TotalMilliseconds:F2}ms)");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Redis health check failed");
            return HealthCheckResult.Unhealthy("Redis connection failed with managed identity", ex);
        }
    }
}
