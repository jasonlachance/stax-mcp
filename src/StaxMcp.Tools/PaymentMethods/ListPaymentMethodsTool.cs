using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Tools.PaymentMethods;

/// <summary>
/// MCP tool for listing payment methods with pagination and filtering.
/// </summary>
[McpServerToolType]
public sealed class ListPaymentMethodsTool
{
    private readonly IStaxApiClient _staxApiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<ListPaymentMethodsTool> _logger;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    public ListPaymentMethodsTool(
        IStaxApiClient staxApiClient,
        IDistributedCache cache,
        ILogger<ListPaymentMethodsTool> logger)
    {
        _staxApiClient = staxApiClient ?? throw new ArgumentNullException(nameof(staxApiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Lists payment methods from the Stax API with pagination and optional filtering.
    /// </summary>
    /// <param name="page">Page number (1-indexed, default: 1).</param>
    /// <param name="pageSize">Number of items per page (default: 20, max: 100).</param>
    /// <param name="customerId">Optional: Filter by customer ID.</param>
    /// <param name="method">Optional: Filter by payment method type (card, bank_account).</param>
    /// <param name="isDefault">Optional: Filter by default status (true, false).</param>
    /// <param name="sortBy">Optional: Sort field (created, default: created).</param>
    /// <param name="sortOrder">Optional: Sort order (asc, desc, default: desc).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated list of payment methods as JSON string.</returns>
    [McpServerTool]
    [Description("Retrieves a paginated list of Stax payment methods with optional filtering by customer, payment type, default status, and sorting options.")]
    public async Task<string> ListPaymentMethodsAsync(
        [Description("Page number (1-indexed, default: 1)")] int page = 1,
        [Description("Number of items per page (default: 20, max: 100)")] int pageSize = DefaultPageSize,
        [Description("Optional: Filter by customer ID")] string? customerId = null,
        [Description("Optional: Filter by method type (card, bank_account)")] string? method = null,
        [Description("Optional: Filter by default status (true, false)")] bool? isDefault = null,
        [Description("Optional: Sort field (created)")] string? sortBy = null,
        [Description("Optional: Sort order (asc, desc)")] string? sortOrder = null,
        CancellationToken cancellationToken = default)
    {
        // Validate and normalize input parameters
        var validationError = ValidateInputParameters(page, pageSize, method, sortBy, sortOrder);
        if (validationError != null)
        {
            _logger.LogWarning("Invalid input parameters: {Error}", validationError);
            return JsonSerializer.Serialize(new
            {
                error = validationError,
                code = "INVALID_INPUT"
            });
        }

        // Normalize parameters
        var normalizedPageSize = Math.Min(pageSize, MaxPageSize);
        var normalizedPage = Math.Max(page, 1);

        _logger.LogInformation(
            "Listing payment methods: Page={Page}, PageSize={PageSize}, CustomerId={CustomerId}, Method={Method}, IsDefault={IsDefault}",
            normalizedPage, normalizedPageSize, customerId ?? "all", method ?? "all", isDefault?.ToString() ?? "all");

        try
        {
            // Build cache key
            var cacheKey = BuildCacheKey(normalizedPage, normalizedPageSize, customerId, method, isDefault, sortBy, sortOrder);

            // Check cache first
            var cachedData = await _cache.GetStringAsync(cacheKey, cancellationToken);
            if (!string.IsNullOrEmpty(cachedData))
            {
                _logger.LogDebug("Payment methods list found in cache");
                return cachedData;
            }

            // Build query parameters
            var queryParams = BuildQueryParameters(
                normalizedPage, normalizedPageSize, customerId, method, isDefault, sortBy, sortOrder);

            // Fetch from API
            var response = await _staxApiClient.GetAsync<PaymentMethodListResponse>(
                "/payment-methods",
                queryParams,
                cancellationToken);

            if (response?.Data == null)
            {
                _logger.LogWarning("Empty response received from payment methods list endpoint");
                return JsonSerializer.Serialize(new
                {
                    error = "No data received from API",
                    code = "EMPTY_RESPONSE"
                });
            }

            // Serialize and cache
            var jsonResult = JsonSerializer.Serialize(response, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            await _cache.SetStringAsync(
                cacheKey,
                jsonResult,
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = CacheDuration
                },
                cancellationToken);

            _logger.LogInformation(
                "Retrieved {Count} payment methods (Page {Page}/{TotalPages}, Total: {Total})",
                response.Data.Count,
                response.Pagination?.CurrentPage ?? normalizedPage,
                response.Pagination?.TotalPages ?? 1,
                response.Pagination?.Total ?? response.Data.Count);

            return jsonResult;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Authentication failed when listing payment methods");
            return JsonSerializer.Serialize(new
            {
                error = "Authentication failed - check API key configuration",
                code = "UNAUTHORIZED"
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(ex, "Rate limit exceeded when listing payment methods");
            return JsonSerializer.Serialize(new
            {
                error = "Rate limit exceeded - please try again later",
                code = "RATE_LIMIT_EXCEEDED"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listing payment methods");
            return JsonSerializer.Serialize(new
            {
                error = "An error occurred while retrieving payment methods",
                code = "INTERNAL_ERROR",
                message = ex.Message
            });
        }
    }

    private static string? ValidateInputParameters(
        int page,
        int pageSize,
        string? method,
        string? sortBy,
        string? sortOrder)
    {
        if (page < 1)
        {
            return "Page number must be at least 1";
        }

        if (pageSize < 1)
        {
            return "Page size must be at least 1";
        }

        // Validate method type (if provided)
        if (!string.IsNullOrWhiteSpace(method))
        {
            var validMethods = new[] { "card", "bank_account" };
            if (!validMethods.Contains(method.ToLowerInvariant()))
            {
                return $"Invalid method type - must be one of: {string.Join(", ", validMethods)}";
            }
        }

        // Validate sortBy field (if provided)
        if (!string.IsNullOrWhiteSpace(sortBy))
        {
            var validSortFields = new[] { "created" };
            if (!validSortFields.Contains(sortBy.ToLowerInvariant()))
            {
                return $"Invalid sort field - must be one of: {string.Join(", ", validSortFields)}";
            }
        }

        // Validate sortOrder (if provided)
        if (!string.IsNullOrWhiteSpace(sortOrder))
        {
            var validSortOrders = new[] { "asc", "desc" };
            if (!validSortOrders.Contains(sortOrder.ToLowerInvariant()))
            {
                return "Invalid sort order - must be 'asc' or 'desc'";
            }
        }

        return null;
    }

    private static string BuildCacheKey(
        int page,
        int pageSize,
        string? customerId,
        string? method,
        bool? isDefault,
        string? sortBy,
        string? sortOrder)
    {
        var parts = new List<string>
        {
            "payment-methods",
            $"p{page}",
            $"s{pageSize}"
        };

        if (!string.IsNullOrWhiteSpace(customerId))
            parts.Add($"c{customerId}");

        if (!string.IsNullOrWhiteSpace(method))
            parts.Add($"m{method}");

        if (isDefault.HasValue)
            parts.Add($"d{isDefault.Value}");

        if (!string.IsNullOrWhiteSpace(sortBy))
            parts.Add($"sb{sortBy}");

        if (!string.IsNullOrWhiteSpace(sortOrder))
            parts.Add($"so{sortOrder}");

        return string.Join(":", parts);
    }

    private static Dictionary<string, string> BuildQueryParameters(
        int page,
        int pageSize,
        string? customerId,
        string? method,
        bool? isDefault,
        string? sortBy,
        string? sortOrder)
    {
        var queryParams = new Dictionary<string, string>
        {
            ["page"] = page.ToString(),
            ["per_page"] = pageSize.ToString()
        };

        if (!string.IsNullOrWhiteSpace(customerId))
            queryParams["customer_id"] = customerId;

        if (!string.IsNullOrWhiteSpace(method))
            queryParams["method"] = method;

        if (isDefault.HasValue)
            queryParams["is_default"] = isDefault.Value.ToString().ToLowerInvariant();

        if (!string.IsNullOrWhiteSpace(sortBy))
            queryParams["sort_by"] = sortBy;

        if (!string.IsNullOrWhiteSpace(sortOrder))
            queryParams["sort_order"] = sortOrder;

        return queryParams;
    }
}
