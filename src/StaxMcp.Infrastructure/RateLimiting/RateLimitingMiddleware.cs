using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace StaxMcp.Infrastructure.RateLimiting;

/// <summary>
/// Middleware that applies rate limiting to requests.
/// </summary>
public sealed class RateLimitingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IDistributedRateLimiter _rateLimiter;
    private readonly RateLimitingOptions _options;
    private readonly ILogger<RateLimitingMiddleware> _logger;

    public RateLimitingMiddleware(
        RequestDelegate next,
        IDistributedRateLimiter rateLimiter,
        IOptions<RateLimitingOptions> options,
        ILogger<RateLimitingMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _rateLimiter = rateLimiter ?? throw new ArgumentNullException(nameof(rateLimiter));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_options.Enabled)
        {
            await _next(context);
            return;
        }

        // Get client identifier (prefer X-Client-Id header, fallback to IP)
        var clientId = context.Request.Headers["X-Client-Id"].FirstOrDefault()
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        var rateLimitKey = $"client:{clientId}";

        try
        {
            var result = await _rateLimiter.CheckRateLimitAsync(rateLimitKey, context.RequestAborted);

            // Add rate limit headers to response
            context.Response.Headers["X-RateLimit-Limit"] = result.Limit.ToString();
            context.Response.Headers["X-RateLimit-Remaining"] = result.Remaining.ToString();
            context.Response.Headers["X-RateLimit-Reset"] = new DateTimeOffset(result.ResetAt).ToUnixTimeSeconds().ToString();

            if (!result.IsAllowed)
            {
                _logger.LogWarning(
                    "Rate limit exceeded for client {ClientId}. Limit: {Limit}, Reset at: {ResetAt}",
                    clientId, result.Limit, result.ResetAt);

                context.Response.Headers["Retry-After"] = result.RetryAfterSeconds.ToString();
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.Response.ContentType = "application/json";

                var errorResponse = System.Text.Json.JsonSerializer.Serialize(new
                {
                    error = "rate_limit_exceeded",
                    message = "Too many requests. Please try again later.",
                    limit = result.Limit,
                    reset_at = result.ResetAt.ToString("o"),
                    retry_after_seconds = result.RetryAfterSeconds
                });

                await context.Response.WriteAsync(errorResponse);
                return;
            }

            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in rate limiting middleware for client {ClientId}", clientId);
            
            // On error, allow request through (fail open)
            await _next(context);
        }
    }
}
