using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Tools.Transactions;

/// <summary>
/// MCP tool for listing transactions with pagination and filtering.
/// </summary>
[McpServerToolType]
public sealed class ListTransactionsTool
{
    private readonly IStaxApiClient _staxApiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<ListTransactionsTool> _logger;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    public ListTransactionsTool(
        IStaxApiClient staxApiClient,
        IDistributedCache cache,
        ILogger<ListTransactionsTool> logger)
    {
        _staxApiClient = staxApiClient ?? throw new ArgumentNullException(nameof(staxApiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Lists transactions from the Stax API with pagination and optional filtering.
    /// </summary>
    /// <param name="page">Page number (1-indexed, default: 1).</param>
    /// <param name="pageSize">Number of items per page (default: 20, max: 100).</param>
    /// <param name="customerId">Optional: Filter by customer ID.</param>
    /// <param name="status">Optional: Filter by transaction status (approved, declined, pending, etc.).</param>
    /// <param name="startDate">Optional: Filter transactions created on or after this date (ISO 8601 format).</param>
    /// <param name="endDate">Optional: Filter transactions created on or before this date (ISO 8601 format).</param>
    /// <param name="sortBy">Optional: Sort field (created, total, default: created).</param>
    /// <param name="sortOrder">Optional: Sort order (asc, desc, default: desc).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated list of transactions as JSON string.</returns>
    [McpServerTool]
    [Description("Retrieves a paginated list of Stax payment transactions with optional filtering by customer, status, date range, and sorting options.")]
    public async Task<string> ListTransactionsAsync(
        [Description("Page number (1-indexed, default: 1)")] int page = 1,
        [Description("Number of items per page (default: 20, max: 100)")] int pageSize = DefaultPageSize,
        [Description("Optional: Filter by customer ID")] string? customerId = null,
        [Description("Optional: Filter by status (approved, declined, pending)")] string? status = null,
        [Description("Optional: Start date filter (ISO 8601 format, e.g., 2024-01-01)")] string? startDate = null,
        [Description("Optional: End date filter (ISO 8601 format)")] string? endDate = null,
        [Description("Optional: Sort field (created, total)")] string? sortBy = null,
        [Description("Optional: Sort order (asc, desc)")] string? sortOrder = null,
        CancellationToken cancellationToken = default)
    {
        // Validate and normalize input parameters
        var validationError = ValidateInputParameters(page, pageSize, startDate, endDate, status, sortBy, sortOrder);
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
            "Listing transactions: Page={Page}, PageSize={PageSize}, CustomerId={CustomerId}, Status={Status}",
            normalizedPage, normalizedPageSize, customerId ?? "all", status ?? "all");

        try
        {
            // Build cache key
            var cacheKey = BuildCacheKey(normalizedPage, normalizedPageSize, customerId, status, startDate, endDate, sortBy, sortOrder);

            // Check cache first
            var cachedData = await _cache.GetStringAsync(cacheKey, cancellationToken);
            if (!string.IsNullOrEmpty(cachedData))
            {
                _logger.LogDebug("Transaction list found in cache");
                return cachedData;
            }

            // Build query parameters
            var queryParams = BuildQueryParameters(
                normalizedPage, normalizedPageSize, customerId, status, startDate, endDate, sortBy, sortOrder);

            // Fetch from API
            var response = await _staxApiClient.GetAsync<TransactionListResponse>(
                "/transactions",
                queryParams,
                cancellationToken);

            if (response?.Data == null)
            {
                _logger.LogWarning("Empty response received from transactions list endpoint");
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
                "Retrieved {Count} transactions (Page {Page}/{TotalPages}, Total: {Total})",
                response.Data.Count,
                response.Pagination?.CurrentPage ?? normalizedPage,
                response.Pagination?.TotalPages ?? 1,
                response.Pagination?.Total ?? response.Data.Count);

            return jsonResult;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Authentication failed when listing transactions");
            return JsonSerializer.Serialize(new
            {
                error = "Authentication failed - check API key configuration",
                code = "UNAUTHORIZED"
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(ex, "Rate limit exceeded when listing transactions");
            return JsonSerializer.Serialize(new
            {
                error = "Rate limit exceeded - please try again later",
                code = "RATE_LIMIT_EXCEEDED"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error listing transactions");
            return JsonSerializer.Serialize(new
            {
                error = "An error occurred while retrieving transactions",
                code = "INTERNAL_ERROR",
                message = ex.Message
            });
        }
    }

    private static string? ValidateInputParameters(
        int page,
        int pageSize,
        string? startDate,
        string? endDate,
        string? status,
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

        // Validate date formats if provided
        if (!string.IsNullOrWhiteSpace(startDate) && !IsValidIso8601Date(startDate))
        {
            return "Invalid start date format - use ISO 8601 (e.g., 2024-01-01)";
        }

        if (!string.IsNullOrWhiteSpace(endDate) && !IsValidIso8601Date(endDate))
        {
            return "Invalid end date format - use ISO 8601 (e.g., 2024-12-31)";
        }

        // Validate date range
        if (!string.IsNullOrWhiteSpace(startDate) && !string.IsNullOrWhiteSpace(endDate))
        {
            if (DateTime.TryParse(startDate, out var start) && DateTime.TryParse(endDate, out var end))
            {
                if (start > end)
                {
                    return "Start date cannot be after end date";
                }
            }
        }

        // Validate status values (if provided)
        if (!string.IsNullOrWhiteSpace(status))
        {
            var validStatuses = new[] { "approved", "declined", "pending", "failed", "voided", "refunded" };
            if (!validStatuses.Contains(status.ToLowerInvariant()))
            {
                return $"Invalid status - must be one of: {string.Join(", ", validStatuses)}";
            }
        }

        // Validate sortBy field (if provided)
        if (!string.IsNullOrWhiteSpace(sortBy))
        {
            var validSortFields = new[] { "created", "total" };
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
        string? status,
        string? startDate,
        string? endDate,
        string? sortBy,
        string? sortOrder)
    {
        var parts = new List<string>
        {
            "transactions",
            $"p{page}",
            $"s{pageSize}"
        };

        if (!string.IsNullOrWhiteSpace(customerId))
            parts.Add($"c{customerId}");

        if (!string.IsNullOrWhiteSpace(status))
            parts.Add($"st{status}");

        if (!string.IsNullOrWhiteSpace(startDate))
            parts.Add($"sd{startDate}");

        if (!string.IsNullOrWhiteSpace(endDate))
            parts.Add($"ed{endDate}");

        if (!string.IsNullOrWhiteSpace(sortBy))
            parts.Add($"sb{sortBy}");

        if (!string.IsNullOrWhiteSpace(sortOrder))
            parts.Add($"so{sortOrder}");

        return string.Join(":", parts);
    }

    private static bool IsValidIso8601Date(string date)
    {
        // Strict ISO 8601 format check: YYYY-MM-DD or YYYY-MM-DDTHH:MM:SS
        // Using regex to ensure only hyphen-separated dates are accepted
        var iso8601Pattern = @"^\d{4}-\d{2}-\d{2}(T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})?)?$";
        if (!System.Text.RegularExpressions.Regex.IsMatch(date, iso8601Pattern))
        {
            return false;
        }

        // Additionally verify it's a valid date
        return DateTime.TryParse(date, out _);
    }

    private static Dictionary<string, string> BuildQueryParameters(
        int page,
        int pageSize,
        string? customerId,
        string? status,
        string? startDate,
        string? endDate,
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

        if (!string.IsNullOrWhiteSpace(status))
            queryParams["status"] = status;

        if (!string.IsNullOrWhiteSpace(startDate))
            queryParams["start_date"] = startDate;

        if (!string.IsNullOrWhiteSpace(endDate))
            queryParams["end_date"] = endDate;

        if (!string.IsNullOrWhiteSpace(sortBy))
            queryParams["sort_by"] = sortBy;

        if (!string.IsNullOrWhiteSpace(sortOrder))
            queryParams["sort_order"] = sortOrder;

        return queryParams;
    }
}
