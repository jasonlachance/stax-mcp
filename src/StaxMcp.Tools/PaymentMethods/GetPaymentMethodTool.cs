using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Tools.PaymentMethods;

[McpServerToolType]
public sealed class GetPaymentMethodTool
{
    private readonly IStaxApiClient _staxApiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<GetPaymentMethodTool> _logger;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    public GetPaymentMethodTool(
        IStaxApiClient staxApiClient,
        IDistributedCache cache,
        ILogger<GetPaymentMethodTool> _logger)
    {
        _staxApiClient = staxApiClient;
        _cache = cache;
        this._logger = _logger;
    }

    [McpServerTool]
    [Description("Retrieves detailed information about a specific Stax payment method by its ID. Returns payment method details including card/bank information, billing address, expiration date, and metadata. Commonly used to display saved payment methods or verify payment method details before processing transactions.")]
    public async Task<string> GetPaymentMethodAsync(
        [Description("The unique payment method ID (e.g., pm_abc123)")] string paymentMethodId,
        CancellationToken cancellationToken = default)
    {
        // Validate input
        if (string.IsNullOrWhiteSpace(paymentMethodId))
        {
            return JsonSerializer.Serialize(new
            {
                error = "INVALID_INPUT",
                message = "Payment method ID cannot be empty"
            });
        }

        // Check cache first (isolate cache exceptions to allow API fallback)
        var cacheKey = $"payment-method:{paymentMethodId}";
        string? cachedData = null;
        try
        {
            cachedData = await _cache.GetStringAsync(cacheKey, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cache error retrieving payment method {PaymentMethodId}, will fetch from API", paymentMethodId);
        }

        if (!string.IsNullOrEmpty(cachedData))
        {
            _logger.LogInformation("Cache hit for payment method {PaymentMethodId}", paymentMethodId);
            return cachedData;
        }

        try
        {

            // Fetch from API
            _logger.LogInformation("Fetching payment method {PaymentMethodId} from Stax API", paymentMethodId);
            var paymentMethod = await _staxApiClient.GetAsync<PaymentMethod>(
                $"/payment-method/{paymentMethodId}",
                cancellationToken);

            if (paymentMethod == null)
            {
                return JsonSerializer.Serialize(new
                {
                    error = "NOT_FOUND",
                    message = $"Payment method not found: {paymentMethodId}",
                    payment_method_id = paymentMethodId
                });
            }

            // Serialize and cache
            var jsonResult = JsonSerializer.Serialize(paymentMethod, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            var cacheOptions = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = CacheDuration
            };

            try
            {
                await _cache.SetStringAsync(cacheKey, jsonResult, cacheOptions, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to cache payment method {PaymentMethodId}, continuing without cache", paymentMethodId);
            }

            _logger.LogInformation(
                "Successfully retrieved payment method {PaymentMethodId} (Type: {Method}, Last4: {LastFour})",
                paymentMethodId, paymentMethod.Method, paymentMethod.LastFour);

            return jsonResult;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Unauthorized access when fetching payment method {PaymentMethodId}", paymentMethodId);
            return JsonSerializer.Serialize(new
            {
                error = "UNAUTHORIZED",
                message = "Invalid or expired API credentials"
            });
        }
        catch (KeyNotFoundException ex)
        {
            _logger.LogWarning(ex, "Payment method {PaymentMethodId} not found", paymentMethodId);
            return JsonSerializer.Serialize(new
            {
                error = "NOT_FOUND",
                message = $"Payment method not found: {paymentMethodId}",
                payment_method_id = paymentMethodId
            });
        }
        catch (HttpRequestException ex) when (ex.Message.Contains("429"))
        {
            _logger.LogWarning(ex, "Rate limit exceeded when fetching payment method {PaymentMethodId}", paymentMethodId);
            return JsonSerializer.Serialize(new
            {
                error = "RATE_LIMIT_EXCEEDED",
                message = "API rate limit exceeded. Please retry after a short delay."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error fetching payment method {PaymentMethodId}", paymentMethodId);
            return JsonSerializer.Serialize(new
            {
                error = "INTERNAL_ERROR",
                message = "An unexpected error occurred while fetching the payment method",
                details = ex.Message
            });
        }
    }
}
