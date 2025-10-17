using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Tools.Customers;

/// <summary>
/// MCP tool for retrieving customer details from Stax API.
/// </summary>
[McpServerToolType]
public sealed class GetCustomerTool
{
    private readonly IStaxApiClient _staxApiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<GetCustomerTool> _logger;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    public GetCustomerTool(
        IStaxApiClient staxApiClient,
        IDistributedCache cache,
        ILogger<GetCustomerTool> logger)
    {
        _staxApiClient = staxApiClient ?? throw new ArgumentNullException(nameof(staxApiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Gets customer details by ID from the Stax API.
    /// </summary>
    /// <param name="customerId">The unique customer identifier (e.g., cust_abc123).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Customer details as JSON string.</returns>
    [McpServerTool]
    [Description("Retrieves detailed information about a specific Stax customer by their ID, including contact details, address, and metadata.")]
    public async Task<string> GetCustomerAsync(
        [Description("The unique customer ID (e.g., cust_abc123)")] string customerId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(customerId))
        {
            _logger.LogWarning("GetCustomer called with empty customer ID");
            return JsonSerializer.Serialize(new
            {
                error = "Customer ID is required",
                code = "INVALID_INPUT"
            });
        }

        _logger.LogInformation("Retrieving customer {CustomerId}", customerId);

        // Check cache first (isolate cache exceptions to allow API fallback)
        var cacheKey = $"customer:{customerId}";
        string? cachedData = null;
        try
        {
            cachedData = await _cache.GetStringAsync(cacheKey, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cache error retrieving customer {CustomerId}, will fetch from API", customerId);
        }

        if (!string.IsNullOrEmpty(cachedData))
        {
            _logger.LogDebug("Customer {CustomerId} found in cache", customerId);
            return cachedData;
        }

        try
        {

            // Fetch from API
            var customer = await _staxApiClient.GetAsync<Customer>(
                $"/customer/{customerId}",
                cancellationToken);

            if (customer == null)
            {
                _logger.LogWarning("Customer {CustomerId} not found", customerId);
                return JsonSerializer.Serialize(new
                {
                    error = "Customer not found",
                    code = "NOT_FOUND",
                    customer_id = customerId
                });
            }

            // Serialize and cache
            var jsonResult = JsonSerializer.Serialize(customer, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            try
            {
                await _cache.SetStringAsync(
                    cacheKey,
                    jsonResult,
                    new DistributedCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = CacheDuration
                    },
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to cache customer {CustomerId}, continuing without cache", customerId);
            }

            _logger.LogInformation(
                "Customer {CustomerId} retrieved successfully (Email: {Email}, Company: {Company})",
                customerId,
                customer.Email,
                customer.Company);

            return jsonResult;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Authentication failed when retrieving customer {CustomerId}", customerId);
            return JsonSerializer.Serialize(new
            {
                error = "Authentication failed - check API key configuration",
                code = "UNAUTHORIZED"
            });
        }
        catch (KeyNotFoundException ex)
        {
            _logger.LogWarning(ex, "Customer {CustomerId} not found", customerId);
            return JsonSerializer.Serialize(new
            {
                error = "Customer not found",
                code = "NOT_FOUND",
                customer_id = customerId
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(ex, "Rate limit exceeded when retrieving customer {CustomerId}", customerId);
            return JsonSerializer.Serialize(new
            {
                error = "Rate limit exceeded - please try again later",
                code = "RATE_LIMIT_EXCEEDED"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving customer {CustomerId}", customerId);
            return JsonSerializer.Serialize(new
            {
                error = "An error occurred while retrieving the customer",
                code = "INTERNAL_ERROR",
                message = ex.Message
            });
        }
    }
}
