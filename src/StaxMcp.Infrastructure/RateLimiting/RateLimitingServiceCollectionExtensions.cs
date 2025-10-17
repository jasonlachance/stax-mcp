using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace StaxMcp.Infrastructure.RateLimiting;

/// <summary>
/// Extension methods for configuring rate limiting services.
/// </summary>
public static class RateLimitingServiceCollectionExtensions
{
    /// <summary>
    /// Adds distributed rate limiting services to the service collection.
    /// </summary>
    public static IServiceCollection AddDistributedRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Configure options from configuration
        services.Configure<RateLimitingOptions>(
            configuration.GetSection("RateLimiting"));

        // Register rate limiter - only if Redis IConnectionMultiplexer is available
        // This allows the rate limiter to be registered conditionally based on Redis availability
        services.AddSingleton<IDistributedRateLimiter>(sp =>
        {
            var redis = sp.GetService<StackExchange.Redis.IConnectionMultiplexer>();
            if (redis == null)
            {
                throw new InvalidOperationException(
                    "IConnectionMultiplexer is not registered. Ensure Redis is configured before adding distributed rate limiting. " +
                    "Add Redis configuration with AddSingleton<IConnectionMultiplexer> before calling AddDistributedRateLimiting.");
            }

            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<RateLimitingOptions>>();
            var logger = sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<RedisDistributedRateLimiter>>();
            return new RedisDistributedRateLimiter(redis, options, logger);
        });

        // Register health check
        services.AddHealthChecks()
            .AddCheck<RateLimitHealthCheck>(
                "rate_limiter",
                tags: new[] { "rate-limiter", "redis" });

        return services;
    }

    /// <summary>
    /// Adds rate limiting middleware to the application pipeline.
    /// </summary>
    public static IApplicationBuilder UseDistributedRateLimiting(this IApplicationBuilder app)
    {
        return app.UseMiddleware<RateLimitingMiddleware>();
    }
}
