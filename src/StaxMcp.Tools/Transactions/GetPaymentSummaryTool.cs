using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Tools.Transactions;

/// <summary>
/// Provides aggregated payment summary statistics and analytics.
/// Implements caching, validation, and error handling following established patterns.
/// </summary>
[McpServerToolType]
public sealed class GetPaymentSummaryTool
{
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<GetPaymentSummaryTool> _logger;

    /// <summary>
    /// Cache key prefix for payment summary data.
    /// </summary>
    private const string CacheKeyPrefix = "payment_summary";

    /// <summary>
    /// Cache expiration time (5 minutes).
    /// </summary>
    private static readonly TimeSpan CacheExpiration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Maximum number of top customers to include in summary.
    /// </summary>
    private const int MaxTopCustomers = 10;

    public GetPaymentSummaryTool(
        IStaxApiClient apiClient,
        IDistributedCache cache,
        ILogger<GetPaymentSummaryTool> logger)
    {
        _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Retrieves aggregated payment summary statistics for the specified date range.
    /// Includes overall statistics, payment method distribution, daily breakdown, and top customers.
    /// </summary>
    /// <param name="startDate">Start date for the summary period (YYYY-MM-DD format)</param>
    /// <param name="endDate">End date for the summary period (YYYY-MM-DD format)</param>
    /// <param name="includeFailures">Whether to include failed transactions in statistics (default: true)</param>
    /// <returns>Aggregated payment summary with statistics and analytics</returns>
    [Description("Retrieves aggregated payment summary statistics and analytics for the specified date range")]
    public async Task<PaymentSummaryResponse> ExecuteAsync(
        [Description("Start date for the summary period (YYYY-MM-DD format)")] string startDate,
        [Description("End date for the summary period (YYYY-MM-DD format)")] string endDate,
        [Description("Whether to include failed transactions in statistics")] bool includeFailures = true)
    {
        try
        {
            ValidateParameters(startDate, endDate);

            var (startDateTime, endDateTime) = ParseDateRange(startDate, endDate);
            var cacheKey = BuildCacheKey(startDate, endDate, includeFailures);

            _logger.LogInformation(
                "Retrieving payment summary for period {StartDate} to {EndDate}, include failures: {IncludeFailures}",
                startDate, endDate, includeFailures);

            // Try to get from cache first
            var cachedResult = await GetFromCacheAsync(cacheKey);
            if (cachedResult != null)
            {
                _logger.LogInformation("Payment summary retrieved from cache for key: {CacheKey}", cacheKey);
                return cachedResult;
            }

            // Fetch transactions from API
            var transactions = await FetchTransactionsAsync(startDate, endDate);

            // Generate payment summary analytics
            var summary = GeneratePaymentSummary(transactions, startDateTime, endDateTime, includeFailures);

            // Cache the result
            await CacheResultAsync(cacheKey, summary);

            _logger.LogInformation(
                "Payment summary generated successfully: {TotalTransactions} transactions, {TotalAmount} total amount",
                summary.Summary.TotalTransactions, summary.Summary.TotalAmount);

            return summary;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving payment summary for period {StartDate} to {EndDate}",
                startDate, endDate);
            throw;
        }
    }

    /// <summary>
    /// Validates the input parameters for the payment summary request.
    /// </summary>
    private static void ValidateParameters(string startDate, string endDate)
    {
        if (string.IsNullOrWhiteSpace(startDate))
        {
            throw new ArgumentNullException(nameof(startDate), "Start date is required");
        }

        if (string.IsNullOrWhiteSpace(endDate))
        {
            throw new ArgumentNullException(nameof(endDate), "End date is required");
        }

        if (!DateTime.TryParseExact(startDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var start))
        {
            throw new ArgumentException("Start date must be in YYYY-MM-DD format", nameof(startDate));
        }

        if (!DateTime.TryParseExact(endDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var end))
        {
            throw new ArgumentException("End date must be in YYYY-MM-DD format", nameof(endDate));
        }

        if (start > end)
        {
            throw new ArgumentException("Start date cannot be after end date");
        }

        if (start > DateTime.UtcNow.Date)
        {
            throw new ArgumentException("Start date cannot be in the future");
        }

        var daysDifference = (end - start).TotalDays;
        if (daysDifference > 365)
        {
            throw new ArgumentException("Date range cannot exceed 365 days");
        }
    }

    /// <summary>
    /// Parses the date range strings into DateTime objects.
    /// </summary>
    private static (DateTime startDateTime, DateTime endDateTime) ParseDateRange(string startDate, string endDate)
    {
        var startDateTime = DateTime.ParseExact(startDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var endDateTime = DateTime.ParseExact(endDate, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            .AddDays(1).AddTicks(-1); // End of the end date

        return (startDateTime, endDateTime);
    }

    /// <summary>
    /// Builds a cache key for the payment summary request.
    /// </summary>
    private static string BuildCacheKey(string startDate, string endDate, bool includeFailures)
    {
        return $"{CacheKeyPrefix}:{startDate}:{endDate}:{includeFailures}";
    }

    /// <summary>
    /// Attempts to retrieve the payment summary from cache.
    /// </summary>
    private async Task<PaymentSummaryResponse?> GetFromCacheAsync(string cacheKey)
    {
        try
        {
            var cachedData = await _cache.GetStringAsync(cacheKey);
            if (string.IsNullOrEmpty(cachedData))
            {
                return null;
            }

            return JsonSerializer.Deserialize<PaymentSummaryResponse>(cachedData);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error retrieving payment summary from cache with key: {CacheKey}", cacheKey);
            return null;
        }
    }

    /// <summary>
    /// Fetches all transactions for the specified date range.
    /// </summary>
    private async Task<List<Transaction>> FetchTransactionsAsync(string startDate, string endDate)
    {
        var allTransactions = new List<Transaction>();
        var page = 1;
        const int pageSize = 100;
        bool hasMore;

        do
        {
            var queryParams = new Dictionary<string, string>
            {
                ["page"] = page.ToString(),
                ["per_page"] = pageSize.ToString(),
                ["start_date"] = startDate,
                ["end_date"] = endDate
            };

            var response = await _apiClient.GetAsync<TransactionListResponse>(
                "/transactions", queryParams);

            if (response?.Data != null)
            {
                allTransactions.AddRange(response.Data);
            }

            hasMore = response?.Pagination?.HasNext == true;
            page++;

            _logger.LogDebug("Fetched {Count} transactions, total so far: {Total}",
                response?.Data?.Count ?? 0, allTransactions.Count);

        } while (hasMore);

        return allTransactions;
    }    /// <summary>
    /// Generates comprehensive payment summary analytics from the transaction data.
    /// </summary>
    private PaymentSummaryResponse GeneratePaymentSummary(
        List<Transaction> transactions,
        DateTime startDateTime,
        DateTime endDateTime,
        bool includeFailures)
    {
        var filteredTransactions = includeFailures
            ? transactions
            : transactions.Where(t => t.Status?.Equals("approved", StringComparison.OrdinalIgnoreCase) == true).ToList();

        var successfulTransactions = transactions
            .Where(t => t.Status?.Equals("approved", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();        // Generate overall summary
        var summary = GenerateOverallSummary(filteredTransactions, successfulTransactions, startDateTime, endDateTime);

        // Generate payment method distribution
        var paymentMethodStats = GeneratePaymentMethodStats(successfulTransactions);

        // Generate daily breakdown
        var dailyBreakdown = GenerateDailyBreakdown(transactions, startDateTime, endDateTime);

        // Generate top customers
        var topCustomers = GenerateTopCustomers(successfulTransactions);

        return new PaymentSummaryResponse
        {
            Summary = summary,
            PaymentMethods = paymentMethodStats,
            DailyBreakdown = dailyBreakdown,
            TopCustomers = topCustomers
        };
    }

    /// <summary>
    /// Generates overall payment statistics summary.
    /// </summary>
    private static PaymentSummary GenerateOverallSummary(
        List<Transaction> filteredTransactions,
        List<Transaction> successfulTransactions,
        DateTime startDateTime,
        DateTime endDateTime)
    {
        var totalTransactions = filteredTransactions.Count;
        var successfulCount = successfulTransactions.Count;
        var failedCount = totalTransactions - successfulCount;

        var totalAmount = filteredTransactions.Sum(t => (long)t.Total);
        var successfulAmount = successfulTransactions.Sum(t => (long)t.Total);

        var averageAmount = totalTransactions > 0 ? (decimal)totalAmount / totalTransactions : 0;
        var successRate = totalTransactions > 0 ? (decimal)successfulCount / totalTransactions * 100 : 0;

        return new PaymentSummary
        {
            TotalTransactions = totalTransactions,
            TotalAmount = totalAmount,
            AverageAmount = Math.Round(averageAmount, 2),
            SuccessfulTransactions = successfulCount,
            FailedTransactions = failedCount,
            SuccessRate = Math.Round(successRate, 2),
            SuccessfulAmount = successfulAmount,
            PeriodStart = startDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            PeriodEnd = endDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ")
        };
    }

    /// <summary>
    /// Generates payment method distribution statistics.
    /// </summary>
    private static List<PaymentMethodStats> GeneratePaymentMethodStats(List<Transaction> successfulTransactions)
    {
        if (!successfulTransactions.Any())
        {
            return new List<PaymentMethodStats>();
        }

        var totalTransactions = successfulTransactions.Count;
        var totalAmount = successfulTransactions.Sum(t => (long)t.Total);

        return successfulTransactions
            .Where(t => t.PaymentMethod?.Type != null)
            .GroupBy(t => t.PaymentMethod!.Type!)
            .Select(g => new PaymentMethodStats
            {
                Method = g.Key,
                TransactionCount = g.Count(),
                TotalAmount = g.Sum(t => (long)t.Total),
                Percentage = Math.Round((decimal)g.Count() / totalTransactions * 100, 2),
                AverageAmount = Math.Round((decimal)g.Sum(t => (long)t.Total) / g.Count(), 2)
            })
            .OrderByDescending(s => s.TransactionCount)
            .ToList();
    }

    /// <summary>
    /// Generates daily payment statistics breakdown.
    /// </summary>
    private static List<DailyPaymentStats> GenerateDailyBreakdown(
        List<Transaction> transactions,
        DateTime startDateTime,
        DateTime endDateTime)
    {
        var dailyStats = new List<DailyPaymentStats>();
        var currentDate = startDateTime.Date;

        while (currentDate <= endDateTime.Date)
        {
            var dayTransactions = transactions
                .Where(t => DateTime.TryParse(t.Created, out var createdDate) && createdDate.Date == currentDate)
                .ToList();

            var successfulCount = dayTransactions
                .Count(t => t.Status?.Equals("approved", StringComparison.OrdinalIgnoreCase) == true);

            var successRate = dayTransactions.Count > 0
                ? (decimal)successfulCount / dayTransactions.Count * 100
                : 0;

            dailyStats.Add(new DailyPaymentStats
            {
                Date = currentDate.ToString("yyyy-MM-dd"),
                TransactionCount = dayTransactions.Count,
                TotalAmount = dayTransactions.Sum(t => (long)t.Total),
                SuccessfulCount = successfulCount,
                SuccessRate = Math.Round(successRate, 2)
            });

            currentDate = currentDate.AddDays(1);
        }        return dailyStats.Where(s => s.TransactionCount > 0).ToList();
    }

    /// <summary>
    /// Generates top customers by transaction volume.
    /// </summary>
    private static List<CustomerPaymentStats> GenerateTopCustomers(List<Transaction> successfulTransactions)
    {
        return successfulTransactions
            .Where(t => !string.IsNullOrEmpty(t.Customer?.Id))
            .GroupBy(t => t.Customer!.Id!)
            .Select(g => new CustomerPaymentStats
            {
                CustomerId = g.Key,
                CustomerName = GetCustomerName(g.FirstOrDefault()?.Customer),
                CustomerEmail = g.FirstOrDefault()?.Customer?.Email,
                TransactionCount = g.Count(),
                TotalAmount = g.Sum(t => (long)t.Total),
                AverageAmount = Math.Round((decimal)g.Sum(t => (long)t.Total) / g.Count(), 2),
                LastTransaction = g.Select(t => t.Created).Where(c => !string.IsNullOrEmpty(c)).Max()
            })
            .OrderByDescending(c => c.TotalAmount)
            .Take(MaxTopCustomers)
            .ToList();
    }

    /// <summary>
    /// Gets the customer name from the customer info.
    /// </summary>
    private static string? GetCustomerName(CustomerInfo? customer)
    {
        if (customer == null) return null;

        var firstName = customer.FirstName?.Trim();
        var lastName = customer.LastName?.Trim();

        if (!string.IsNullOrEmpty(firstName) && !string.IsNullOrEmpty(lastName))
        {
            return $"{firstName} {lastName}";
        }

        return firstName ?? lastName;
    }

    /// <summary>
    /// Caches the payment summary result.
    /// </summary>
    private async Task CacheResultAsync(string cacheKey, PaymentSummaryResponse summary)
    {
        try
        {
            var serializedData = JsonSerializer.Serialize(summary);
            var cacheOptions = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = CacheExpiration
            };

            await _cache.SetStringAsync(cacheKey, serializedData, cacheOptions);
            _logger.LogDebug("Payment summary cached with key: {CacheKey}", cacheKey);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error caching payment summary with key: {CacheKey}", cacheKey);
        }
    }
}
