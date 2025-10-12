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

        // Register rate limiter
        services.AddSingleton<IDistributedRateLimiter, RedisDistributedRateLimiter>();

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
