using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Tools.Invoices;

/// <summary>
/// MCP tool for listing invoices with filtering and pagination.
/// </summary>
[McpServerToolType]
public sealed class ListInvoicesTool
{
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<ListInvoicesTool> _logger;
    private const int CacheTtlSeconds = 300; // 5 minutes

    public ListInvoicesTool(
        IStaxApiClient apiClient,
        IDistributedCache cache,
        ILogger<ListInvoicesTool> logger)
    {
        _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Lists invoices with optional filtering by customer, status, and date range.
    /// </summary>
    /// <param name="page">Page number (1-indexed, default: 1).</param>
    /// <param name="pageSize">Number of items per page (default: 20, max: 100).</param>
    /// <param name="customerId">Optional: Filter by customer ID.</param>
    /// <param name="status">Optional: Filter by status (draft, sent, viewed, paid, partially_applied, attempted, deleted).</param>
    /// <param name="startDate">Optional: Filter invoices created after this date (ISO 8601 format).</param>
    /// <param name="endDate">Optional: Filter invoices created before this date (ISO 8601 format).</param>
    /// <param name="sortBy">Optional: Sort field (created, total, due_date).</param>
    /// <param name="sortOrder">Optional: Sort order (asc, desc).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated list of invoices as JSON string.</returns>
    [McpServerTool]
    [Description("Retrieves a paginated list of Stax invoices with optional filtering by customer ID, status (draft/sent/viewed/paid/partially_applied/attempted/deleted), and date range. Returns invoice summaries including total, status, customer info, and timestamps. Supports pagination with customizable page size (max 100). Commonly used for invoice dashboards, customer account pages, and financial reporting.")]
    public async Task<string> ListInvoicesAsync(
        [Description("Page number (1-indexed, default: 1)")] int page = 1,
        [Description("Number of items per page (default: 20, max: 100)")] int pageSize = 20,
        [Description("Optional: Filter by customer ID")] string? customerId = null,
        [Description("Optional: Filter by status (draft, sent, viewed, paid, partially_applied, attempted, deleted)")] string? status = null,
        [Description("Optional: Filter invoices created after this date (ISO 8601 format, e.g., 2024-01-15T00:00:00Z)")] string? startDate = null,
        [Description("Optional: Filter invoices created before this date (ISO 8601 format, e.g., 2024-12-31T23:59:59Z)")] string? endDate = null,
        [Description("Optional: Sort field (created, total, due_date)")] string? sortBy = null,
        [Description("Optional: Sort order (asc, desc)")] string? sortOrder = null,
        CancellationToken cancellationToken = default)
    {
        // Validate input parameters
        var validationError = ValidateInputParameters(page, pageSize, status, startDate, endDate, sortBy, sortOrder);
        if (validationError != null)
        {
            _logger.LogWarning("Invalid input parameters: {Error}", validationError);
            return JsonSerializer.Serialize(new
            {
                success = false,
                error = new
                {
                    code = "INVALID_INPUT",
                    message = validationError
                }
            });
        }

        // Enforce max page size
        pageSize = Math.Min(pageSize, 100);

        // Build cache key
        var cacheKey = BuildCacheKey(page, pageSize, customerId, status, startDate, endDate, sortBy, sortOrder);

        try
        {
            // Check cache first
            var cachedResponse = await _cache.GetStringAsync(cacheKey, cancellationToken);
            if (!string.IsNullOrEmpty(cachedResponse))
            {
                _logger.LogDebug("Cache hit for key: {CacheKey}", cacheKey);
                return cachedResponse;
            }

            _logger.LogDebug("Cache miss for key: {CacheKey}", cacheKey);

            // Build query parameters
            var queryParams = BuildQueryParameters(page, pageSize, customerId, status, startDate, endDate, sortBy, sortOrder);

            _logger.LogInformation(
                "Listing invoices: page={Page}, pageSize={PageSize}, customer={CustomerId}, status={Status}, startDate={StartDate}, endDate={EndDate}",
                page, pageSize, customerId ?? "all", status ?? "all", startDate ?? "all", endDate ?? "all");

            // Call API
            var response = await _apiClient.GetAsync<InvoiceListResponse>("/invoices", queryParams, cancellationToken);

            if (response?.Data == null)
            {
                _logger.LogWarning("API returned null or empty invoice list response");
                return JsonSerializer.Serialize(new
                {
                    success = false,
                    error = new
                    {
                        code = "EMPTY_RESPONSE",
                        message = "API returned null or empty response"
                    }
                });
            }

            _logger.LogInformation(
                "Retrieved {Count} invoices (page {CurrentPage}/{TotalPages}, total: {Total})",
                response.Data.Count,
                response.Pagination?.CurrentPage ?? page,
                response.Pagination?.TotalPages ?? 1,
                response.Pagination?.Total ?? response.Data.Count);

            var successResponse = JsonSerializer.Serialize(new
            {
                success = true,
                data = response
            });

            // Cache the response
            var cacheOptions = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(CacheTtlSeconds)
            };
            await _cache.SetStringAsync(cacheKey, successResponse, cacheOptions, cancellationToken);

            return successResponse;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Unauthorized access while listing invoices");
            return JsonSerializer.Serialize(new
            {
                success = false,
                error = new
                {
                    code = "UNAUTHORIZED",
                    message = "Authentication failed while accessing invoice data"
                }
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(ex, "Rate limit exceeded while listing invoices");
            return JsonSerializer.Serialize(new
            {
                success = false,
                error = new
                {
                    code = "RATE_LIMIT_EXCEEDED",
                    message = "API rate limit exceeded. Please retry after a short delay."
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error while listing invoices");
            return JsonSerializer.Serialize(new
            {
                success = false,
                error = new
                {
                    code = "INTERNAL_ERROR",
                    message = $"An unexpected error occurred: {ex.Message}"
                }
            });
        }
    }

    private static string? ValidateInputParameters(
        int page,
        int pageSize,
        string? status,
        string? startDate,
        string? endDate,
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

        // Validate status if provided
        if (!string.IsNullOrWhiteSpace(status))
        {
            var validStatuses = new[] { "draft", "sent", "viewed", "paid", "partially_applied", "attempted", "deleted" };
            if (!validStatuses.Contains(status.ToLowerInvariant()))
            {
                return $"Invalid status. Must be one of: {string.Join(", ", validStatuses)}";
            }
        }

        // Validate date formats if provided
        if (!string.IsNullOrWhiteSpace(startDate) && !DateTime.TryParse(startDate, out _))
        {
            return "Invalid startDate format. Use ISO 8601 format (e.g., 2024-01-15T00:00:00Z)";
        }

        if (!string.IsNullOrWhiteSpace(endDate) && !DateTime.TryParse(endDate, out _))
        {
            return "Invalid endDate format. Use ISO 8601 format (e.g., 2024-12-31T23:59:59Z)";
        }

        // Validate sortBy if provided
        if (!string.IsNullOrWhiteSpace(sortBy))
        {
            var validSortFields = new[] { "created", "total", "due_date" };
            if (!validSortFields.Contains(sortBy.ToLowerInvariant()))
            {
                return $"Invalid sortBy field. Must be one of: {string.Join(", ", validSortFields)}";
            }
        }

        // Validate sortOrder if provided
        if (!string.IsNullOrWhiteSpace(sortOrder))
        {
            var validSortOrders = new[] { "asc", "desc" };
            if (!validSortOrders.Contains(sortOrder.ToLowerInvariant()))
            {
                return "Invalid sortOrder. Must be 'asc' or 'desc'";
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
        var keyBuilder = new StringBuilder($"invoices:p{page}:s{pageSize}");

        if (!string.IsNullOrWhiteSpace(customerId))
        {
            keyBuilder.Append($":c{customerId}");
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            keyBuilder.Append($":st{status}");
        }

        if (!string.IsNullOrWhiteSpace(startDate))
        {
            keyBuilder.Append($":sd{startDate}");
        }

        if (!string.IsNullOrWhiteSpace(endDate))
        {
            keyBuilder.Append($":ed{endDate}");
        }

        if (!string.IsNullOrWhiteSpace(sortBy))
        {
            keyBuilder.Append($":sb{sortBy}");
        }

        if (!string.IsNullOrWhiteSpace(sortOrder))
        {
            keyBuilder.Append($":so{sortOrder}");
        }

        return keyBuilder.ToString();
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
        {
            queryParams["customer_id"] = customerId;
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            queryParams["status"] = status;
        }

        if (!string.IsNullOrWhiteSpace(startDate))
        {
            queryParams["start_date"] = startDate;
        }

        if (!string.IsNullOrWhiteSpace(endDate))
        {
            queryParams["end_date"] = endDate;
        }

        if (!string.IsNullOrWhiteSpace(sortBy))
        {
            queryParams["sort_by"] = sortBy;
        }

        if (!string.IsNullOrWhiteSpace(sortOrder))
        {
            queryParams["sort_order"] = sortOrder;
        }

        return queryParams;
    }
}
