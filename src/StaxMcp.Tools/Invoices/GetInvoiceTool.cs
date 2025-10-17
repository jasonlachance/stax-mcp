using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Tools.Invoices;

/// <summary>
/// MCP tool for retrieving invoice details from Stax API.
/// </summary>
[McpServerToolType]
public sealed class GetInvoiceTool
{
    private readonly IStaxApiClient _staxApiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<GetInvoiceTool> _logger;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    public GetInvoiceTool(
        IStaxApiClient staxApiClient,
        IDistributedCache cache,
        ILogger<GetInvoiceTool> logger)
    {
        _staxApiClient = staxApiClient ?? throw new ArgumentNullException(nameof(staxApiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Gets invoice details by ID from the Stax API.
    /// </summary>
    /// <param name="invoiceId">The unique invoice identifier (e.g., inv_abc123).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Invoice details as JSON string.</returns>
    [McpServerTool]
    [Description("Retrieves detailed information about a specific Stax invoice by its ID, including customer details, line items, amounts, and status.")]
    public async Task<string> GetInvoiceAsync(
        [Description("The unique invoice ID (e.g., inv_abc123)")] string invoiceId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(invoiceId))
        {
            _logger.LogWarning("GetInvoice called with empty invoice ID");
            return JsonSerializer.Serialize(new
            {
                error = "Invoice ID is required",
                code = "INVALID_INPUT"
            });
        }

        _logger.LogInformation("Retrieving invoice {InvoiceId}", invoiceId);

        // Check cache first (isolate cache exceptions to allow API fallback)
        var cacheKey = $"invoice:{invoiceId}";
        string? cachedData = null;
        try
        {
            cachedData = await _cache.GetStringAsync(cacheKey, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cache error retrieving invoice {InvoiceId}, will fetch from API", invoiceId);
        }

        if (!string.IsNullOrEmpty(cachedData))
        {
            _logger.LogDebug("Invoice {InvoiceId} found in cache", invoiceId);
            return cachedData;
        }

        try
        {

            // Fetch from API
            var invoice = await _staxApiClient.GetAsync<Invoice>(
                $"/invoice/{invoiceId}",
                cancellationToken);

            if (invoice == null)
            {
                _logger.LogWarning("Invoice {InvoiceId} not found", invoiceId);
                return JsonSerializer.Serialize(new
                {
                    error = "Invoice not found",
                    code = "NOT_FOUND",
                    invoice_id = invoiceId
                });
            }

            // Serialize and cache
            var jsonResult = JsonSerializer.Serialize(invoice, new JsonSerializerOptions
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
                _logger.LogWarning(ex, "Failed to cache invoice {InvoiceId}, continuing without cache", invoiceId);
            }

            _logger.LogInformation(
                "Invoice {InvoiceId} retrieved successfully (Status: {Status}, Total: {Total}, Customer: {CustomerId})",
                invoiceId,
                invoice.Status,
                invoice.Total,
                invoice.CustomerId);

            return jsonResult;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Authentication failed when retrieving invoice {InvoiceId}", invoiceId);
            return JsonSerializer.Serialize(new
            {
                error = "Authentication failed - check API key configuration",
                code = "UNAUTHORIZED"
            });
        }
        catch (KeyNotFoundException ex)
        {
            _logger.LogWarning(ex, "Invoice {InvoiceId} not found", invoiceId);
            return JsonSerializer.Serialize(new
            {
                error = "Invoice not found",
                code = "NOT_FOUND",
                invoice_id = invoiceId
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(ex, "Rate limit exceeded when retrieving invoice {InvoiceId}", invoiceId);
            return JsonSerializer.Serialize(new
            {
                error = "Rate limit exceeded - please try again later",
                code = "RATE_LIMIT_EXCEEDED"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving invoice {InvoiceId}", invoiceId);
            return JsonSerializer.Serialize(new
            {
                error = "An error occurred while retrieving the invoice",
                code = "INTERNAL_ERROR",
                message = ex.Message
            });
        }
    }
}
