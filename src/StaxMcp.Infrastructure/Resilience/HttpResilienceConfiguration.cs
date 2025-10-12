using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace StaxMcp.Infrastructure.Resilience;

/// <summary>
/// HTTP resilience configuration for Stax API clients.
/// </summary>
public static class HttpResilienceConfiguration
{
    /// <summary>
    /// Adds HTTP client with standard resilience configuration.
    /// </summary>
    public static IHttpStandardResiliencePipelineBuilder AddStandardResilienceHttpClient(
        this IServiceCollection services,
        string name)
    {
        return services.AddHttpClient(name)
            .AddStandardResilienceHandler(options =>
            {
                // Retry configuration: 3 attempts with exponential backoff
                options.Retry.MaxRetryAttempts = 3;
                options.Retry.Delay = TimeSpan.FromSeconds(2);
                options.Retry.BackoffType = DelayBackoffType.Exponential;
                options.Retry.UseJitter = true;

                // Circuit breaker: 50% failure threshold, 30s break
                options.CircuitBreaker.FailureRatio = 0.5;
                options.CircuitBreaker.MinimumThroughput = 10;
                options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(30);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);

                // Timeout: 30s per attempt
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);

                // Total timeout: 90s
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(90);
            });
    }

    /// <summary>
    /// Adds HTTP client with aggressive resilience for critical operations.
    /// </summary>
    public static IHttpStandardResiliencePipelineBuilder AddAggressiveResilienceHttpClient(
        this IServiceCollection services,
        string name)
    {
        return services.AddHttpClient(name)
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 5;
                options.Retry.Delay = TimeSpan.FromSeconds(1);
                options.Retry.BackoffType = DelayBackoffType.Exponential;
                options.Retry.UseJitter = true;

                options.CircuitBreaker.FailureRatio = 0.3;
                options.CircuitBreaker.MinimumThroughput = 20;
                options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(60);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(120);

                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(15);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(120);
            });
    }
}
