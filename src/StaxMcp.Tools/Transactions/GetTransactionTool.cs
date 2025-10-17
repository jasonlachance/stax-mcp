using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Tools.Transactions;

/// <summary>
/// MCP tool for retrieving transaction details from Stax API.
/// </summary>
[McpServerToolType]
public sealed class GetTransactionTool
{
    private readonly IStaxApiClient _staxApiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<GetTransactionTool> _logger;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    public GetTransactionTool(
        IStaxApiClient staxApiClient,
        IDistributedCache cache,
        ILogger<GetTransactionTool> logger)
    {
        _staxApiClient = staxApiClient ?? throw new ArgumentNullException(nameof(staxApiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Gets transaction details by ID from the Stax API.
    /// </summary>
    /// <param name="transactionId">The unique transaction identifier (e.g., txn_abc123).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transaction details as JSON string.</returns>
    [McpServerTool]
    [Description("Retrieves detailed information about a specific Stax payment transaction by its ID.")]
    public async Task<string> GetTransactionAsync(
        [Description("The unique transaction ID (e.g., txn_abc123)")] string transactionId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(transactionId))
        {
            _logger.LogWarning("GetTransaction called with empty transaction ID");
            return JsonSerializer.Serialize(new
            {
                error = "Transaction ID is required",
                code = "INVALID_INPUT"
            });
        }

        _logger.LogInformation("Retrieving transaction {TransactionId}", transactionId);

        // Check cache first (isolate cache exceptions to allow API fallback)
        var cacheKey = $"transaction:{transactionId}";
        string? cachedData = null;
        try
        {
            cachedData = await _cache.GetStringAsync(cacheKey, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cache error retrieving transaction {TransactionId}, will fetch from API", transactionId);
        }

        if (!string.IsNullOrEmpty(cachedData))
        {
            _logger.LogDebug("Transaction {TransactionId} found in cache", transactionId);
            return cachedData;
        }

        try
        {

            // Fetch from API
            var transaction = await _staxApiClient.GetAsync<Transaction>(
                $"/transaction/{transactionId}",
                cancellationToken);

            if (transaction == null)
            {
                _logger.LogWarning("Transaction {TransactionId} not found", transactionId);
                return JsonSerializer.Serialize(new
                {
                    error = "Transaction not found",
                    code = "NOT_FOUND",
                    transaction_id = transactionId
                });
            }

            // Serialize and cache
            var jsonResult = JsonSerializer.Serialize(transaction, new JsonSerializerOptions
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
                _logger.LogWarning(ex, "Failed to cache transaction {TransactionId}, continuing without cache", transactionId);
            }

            _logger.LogInformation(
                "Transaction {TransactionId} retrieved successfully (Status: {Status}, Total: {Total})",
                transactionId,
                transaction.Status,
                transaction.Total);

            return jsonResult;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Authentication failed when retrieving transaction {TransactionId}", transactionId);
            return JsonSerializer.Serialize(new
            {
                error = "Authentication failed - check API key configuration",
                code = "UNAUTHORIZED"
            });
        }
        catch (KeyNotFoundException ex)
        {
            _logger.LogWarning(ex, "Transaction {TransactionId} not found", transactionId);
            return JsonSerializer.Serialize(new
            {
                error = "Transaction not found",
                code = "NOT_FOUND",
                transaction_id = transactionId
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(ex, "Rate limit exceeded when retrieving transaction {TransactionId}", transactionId);
            return JsonSerializer.Serialize(new
            {
                error = "Rate limit exceeded - please try again later",
                code = "RATE_LIMIT_EXCEEDED"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving transaction {TransactionId}", transactionId);
            return JsonSerializer.Serialize(new
            {
                error = "An error occurred while retrieving the transaction",
                code = "INTERNAL_ERROR",
                message = ex.Message
            });
        }
    }
}
