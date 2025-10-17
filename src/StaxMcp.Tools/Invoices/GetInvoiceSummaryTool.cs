using System.ComponentModel;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using System.Text.Json;

namespace StaxMcp.Tools.Invoices;

/// <summary>
/// Stax MCP Tool for retrieving comprehensive invoice summaries and AR aging analysis.
/// Provides aggregated invoice statistics including aging analysis, status distribution, and customer insights.
/// </summary>
[McpServerToolType]
public sealed class GetInvoiceSummaryTool
{
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly ILogger<GetInvoiceSummaryTool> _logger;

    /// <summary>
    /// Initializes the GetInvoiceSummaryTool with required dependencies.
    /// </summary>
    /// <param name="apiClient">Stax API client for invoice data access.</param>
    /// <param name="cache">Distributed cache for performance optimization.</param>
    /// <param name="logger">Logger for structured logging and diagnostics.</param>
    public GetInvoiceSummaryTool(IStaxApiClient apiClient, IDistributedCache cache, ILogger<GetInvoiceSummaryTool> logger)
    {
        _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Executes the GetInvoiceSummaryTool to retrieve comprehensive invoice analytics.
    /// </summary>
    /// <param name="startDate">Start date for invoice summary (ISO 8601 format: YYYY-MM-DD).</param>
    /// <param name="endDate">End date for invoice summary (ISO 8601 format: YYYY-MM-DD).</param>
    /// <param name="limit">Maximum number of invoices to analyze (default: 100, max: 1000).</param>
    /// <param name="offset">Number of invoices to skip for pagination (default: 0).</param>
    /// <param name="cancellationToken">Cancellation token for operation cancellation.</param>
    /// <returns>Comprehensive invoice summary with analytics and AR aging analysis.</returns>
    [McpServerTool]
    [Description("Get comprehensive invoice summary statistics and analytics including AR aging analysis, status distribution, daily breakdowns, and customer insights for invoices within a specified date range.")]
    public async Task<InvoiceSummaryResponse> GetInvoiceSummaryAsync(
        [Description("Start date for invoice summary (ISO 8601 format: YYYY-MM-DD)")] string startDate,
        [Description("End date for invoice summary (ISO 8601 format: YYYY-MM-DD)")] string endDate,
        [Description("Maximum number of invoices to analyze (default: 100, max: 1000)")] int? limit = null,
        [Description("Number of invoices to skip for pagination (default: 0)")] int? offset = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(startDate))
        {
            _logger.LogWarning("GetInvoiceSummaryTool called with null or empty startDate");
            throw new ArgumentNullException(nameof(startDate));
        }

        if (string.IsNullOrWhiteSpace(endDate))
        {
            _logger.LogWarning("GetInvoiceSummaryTool called with null or empty endDate");
            throw new ArgumentNullException(nameof(endDate));
        }

        // Validate date parameters
        if (!DateTime.TryParse(startDate, out var parsedStartDate))
        {
            _logger.LogWarning("Invalid start_date format: {StartDate}", startDate);
            throw new ArgumentException($"Invalid start_date format: {startDate}. Expected ISO 8601 format (YYYY-MM-DD).");
        }

        if (!DateTime.TryParse(endDate, out var parsedEndDate))
        {
            _logger.LogWarning("Invalid end_date format: {EndDate}", endDate);
            throw new ArgumentException($"Invalid end_date format: {endDate}. Expected ISO 8601 format (YYYY-MM-DD).");
        }

        if (parsedStartDate > parsedEndDate)
        {
            _logger.LogWarning("Invalid date range: start_date {StartDate} is after end_date {EndDate}",
                startDate, endDate);
            throw new ArgumentException("start_date must be before or equal to end_date");
        }

        // Validate optional parameters
        var validatedLimit = Math.Max(1, Math.Min(limit ?? 100, 1000));

        _logger.LogInformation("Executing GetInvoiceSummaryTool for date range {StartDate} to {EndDate} with per_page {PerPage}",
            startDate, endDate, validatedLimit);

        // Check cache first
        var cacheKey = $"invoice_summary:{startDate}:{endDate}:{validatedLimit}";
        var cachedResult = await _cache.GetStringAsync(cacheKey, cancellationToken);

        if (!string.IsNullOrEmpty(cachedResult))
        {
            _logger.LogDebug("Returning cached invoice summary for key {CacheKey}", cacheKey);

            try
            {
                var cached = JsonSerializer.Deserialize<InvoiceSummaryResponse>(cachedResult);
                if (cached != null)
                {
                    return cached;
                }
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Failed to deserialize cached invoice summary, will fetch fresh data");
            }
        }        try
        {
            // Fetch all invoices across multiple pages
            var allInvoices = new List<Invoice>();
            var page = 1;
            bool hasMore;

            do
            {
                // Build query parameters for invoice API call
                var queryParams = new Dictionary<string, string>
                {
                    ["start_date"] = startDate,
                    ["end_date"] = endDate,
                    ["page"] = page.ToString(),
                    ["per_page"] = validatedLimit.ToString()
                };

                // Fetch invoice data from API
                var response = await _apiClient.GetAsync<InvoiceListResponse>("/invoices", queryParams, cancellationToken);

                if (response?.Data != null && response.Data.Count > 0)
                {
                    allInvoices.AddRange(response.Data);
                }

                hasMore = response?.Pagination?.HasNext == true;
                page++;

                _logger.LogDebug("Fetched {Count} invoices on page {Page}, total so far: {Total}",
                    response?.Data?.Count ?? 0, page - 1, allInvoices.Count);

            } while (hasMore);

            if (allInvoices.Count == 0)
            {
                _logger.LogWarning("No invoice data returned from API for date range {StartDate} to {EndDate}",
                    startDate, endDate);

                return new InvoiceSummaryResponse
                {
                    Summary = new InvoiceSummary
                    {
                        PeriodStart = startDate,
                        PeriodEnd = endDate
                    }
                };
            }

            // Generate comprehensive invoice analytics
            var result = await GenerateInvoiceSummaryAsync(allInvoices, startDate, endDate, cancellationToken);

            // Cache the result for 5 minutes
            await CacheResponseAsync(cacheKey, result, cancellationToken);

            LogInvoiceSummaryGenerated(result);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating invoice summary for date range {StartDate} to {EndDate}",
                startDate, endDate);
            throw;
        }
    }

    /// <summary>
    /// Caches the invoice summary response.
    /// </summary>
    private async Task CacheResponseAsync(string cacheKey, InvoiceSummaryResponse response, CancellationToken cancellationToken)
    {
        var cacheOptions = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
        };

        var serializedResponse = JsonSerializer.Serialize(response);
        await _cache.SetStringAsync(cacheKey, serializedResponse, cacheOptions, cancellationToken);
    }

    /// <summary>
    /// Logs the successful generation of invoice summary.
    /// </summary>
    private void LogInvoiceSummaryGenerated(InvoiceSummaryResponse response)
    {
        var totalInvoices = response.Summary.TotalInvoices;
        var totalAmount = response.Summary.TotalAmount;
        _logger.LogInformation("Generated invoice summary for {InvoiceCount} invoices with total amount {TotalAmount} cents",
            totalInvoices, totalAmount);
    }

    /// <summary>
    /// Generates comprehensive invoice summary analytics from invoice data.
    /// </summary>
    private async Task<InvoiceSummaryResponse> GenerateInvoiceSummaryAsync(IEnumerable<Invoice> invoices,
        string startDate, string endDate, CancellationToken cancellationToken)
    {
        var invoiceList = invoices.ToList();
        var currentDate = DateTime.UtcNow.Date;

        // Generate overall summary
        var summary = GenerateInvoiceSummary(invoiceList, startDate, endDate, currentDate);

        // Generate status distribution
        var statusDistribution = GenerateStatusDistribution(invoiceList);

        // Generate daily breakdown
        var dailyBreakdown = await GenerateDailyBreakdownAsync(invoiceList, startDate, endDate, cancellationToken);

        // Generate aging analysis
        var agingAnalysis = GenerateAgingAnalysis(invoiceList, currentDate);

        // Generate top customers analysis
        var topCustomers = GenerateCustomerAnalysis(invoiceList);

        return new InvoiceSummaryResponse
        {
            Summary = summary,
            StatusDistribution = statusDistribution,
            DailyBreakdown = dailyBreakdown,
            AgingAnalysis = agingAnalysis,
            TopCustomers = topCustomers
        };
    }

    /// <summary>
    /// Generates overall invoice summary statistics.
    /// </summary>
    private InvoiceSummary GenerateInvoiceSummary(List<Invoice> invoices, string startDate, string endDate, DateTime currentDate)
    {
        var totalInvoices = invoices.Count;
        var totalAmount = invoices.Sum(i => (long)i.Total);
        var paidInvoices = invoices.Count(i => string.Equals(i.Status, "paid", StringComparison.OrdinalIgnoreCase));
        var unpaidInvoices = totalInvoices - paidInvoices;

        var paidAmount = invoices
            .Where(i => string.Equals(i.Status, "paid", StringComparison.OrdinalIgnoreCase))
            .Sum(i => (long)i.Total);

        var outstandingAmount = totalAmount - paidAmount;
        var paymentRate = totalInvoices > 0 ? (decimal)paidInvoices / totalInvoices * 100 : 0;
        var averageAmount = totalInvoices > 0 ? (decimal)totalAmount / totalInvoices : 0;

        // Calculate average days to payment for paid invoices
        decimal? averageDaysToPayment = null;
        var paidInvoicesWithDates = invoices
            .Where(i => string.Equals(i.Status, "paid", StringComparison.OrdinalIgnoreCase) &&
                       !string.IsNullOrEmpty(i.Created) &&
                       !string.IsNullOrEmpty(i.PaidAt))
            .ToList();

        if (paidInvoicesWithDates.Any())
        {
            var totalDays = paidInvoicesWithDates.Sum(i =>
            {
                var createdDate = DateTime.Parse(i.Created);
                var paidDate = DateTime.Parse(i.PaidAt!);
                return (paidDate - createdDate).Days;
            });

            averageDaysToPayment = (decimal)totalDays / paidInvoicesWithDates.Count;
        }

        return new InvoiceSummary
        {
            TotalInvoices = totalInvoices,
            TotalAmount = totalAmount,
            AverageAmount = averageAmount,
            PaidInvoices = paidInvoices,
            UnpaidInvoices = unpaidInvoices,
            PaymentRate = paymentRate,
            PaidAmount = paidAmount,
            OutstandingAmount = outstandingAmount,
            AverageDaysToPayment = averageDaysToPayment,
            PeriodStart = startDate,
            PeriodEnd = endDate
        };
    }

    /// <summary>
    /// Generates invoice status distribution statistics.
    /// </summary>
    private List<InvoiceStatusStats> GenerateStatusDistribution(List<Invoice> invoices)
    {
        var totalInvoices = invoices.Count;

        return invoices
            .GroupBy(i => i.Status ?? "unknown")
            .Select(g =>
            {
                var count = g.Count();
                var amount = g.Sum(i => (long)i.Total);
                var percentage = totalInvoices > 0 ? (decimal)count / totalInvoices * 100 : 0;
                var averageAmount = count > 0 ? (decimal)amount / count : 0;

                return new InvoiceStatusStats
                {
                    Status = g.Key,
                    InvoiceCount = count,
                    TotalAmount = amount,
                    Percentage = percentage,
                    AverageAmount = averageAmount
                };
            })
            .OrderByDescending(s => s.InvoiceCount)
            .ToList();
    }

    /// <summary>
    /// Generates daily invoice breakdown statistics.
    /// </summary>
    private async Task<List<DailyInvoiceStats>> GenerateDailyBreakdownAsync(List<Invoice> invoices,
        string startDate, string endDate, CancellationToken cancellationToken)
    {
        await Task.CompletedTask; // For future async operations

        var start = DateTime.Parse(startDate).Date;
        var end = DateTime.Parse(endDate).Date;
        var dailyStats = new Dictionary<DateTime, DailyInvoiceStats>();

        // Initialize all dates in range
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            dailyStats[date] = new DailyInvoiceStats
            {
                Date = date.ToString("yyyy-MM-dd"),
                InvoicesCreated = 0,
                InvoicesPaid = 0,
                CreatedAmount = 0,
                PaidAmount = 0
            };
        }

        // Process invoices created in the date range
        foreach (var invoice in invoices)
        {
            if (DateTime.TryParse(invoice.Created, out DateTime createdDate))
            {
                var dateKey = createdDate.Date;
                if (dailyStats.ContainsKey(dateKey))
                {
                    var existing = dailyStats[dateKey];
                    dailyStats[dateKey] = new DailyInvoiceStats
                    {
                        Date = existing.Date,
                        InvoicesCreated = existing.InvoicesCreated + 1,
                        InvoicesPaid = existing.InvoicesPaid,
                        CreatedAmount = existing.CreatedAmount + (long)invoice.Total,
                        PaidAmount = existing.PaidAmount
                    };
                }
            }

            // Process payments in the date range
            if (!string.IsNullOrEmpty(invoice.PaidAt) &&
                DateTime.TryParse(invoice.PaidAt, out DateTime paidDate) &&
                string.Equals(invoice.Status, "paid", StringComparison.OrdinalIgnoreCase))
            {
                var dateKey = paidDate.Date;
                if (dailyStats.ContainsKey(dateKey))
                {
                    var existing = dailyStats[dateKey];
                    dailyStats[dateKey] = new DailyInvoiceStats
                    {
                        Date = existing.Date,
                        InvoicesCreated = existing.InvoicesCreated,
                        InvoicesPaid = existing.InvoicesPaid + 1,
                        CreatedAmount = existing.CreatedAmount,
                        PaidAmount = existing.PaidAmount + (long)invoice.Total
                    };
                }
            }
        }

        return dailyStats.Values
            .OrderBy(d => d.Date)
            .ToList();
    }

    /// <summary>
    /// Generates accounts receivable aging analysis.
    /// </summary>
    private InvoiceAgingAnalysis GenerateAgingAnalysis(List<Invoice> invoices, DateTime currentDate)
    {
        var unpaidInvoices = invoices
            .Where(i => !string.Equals(i.Status, "paid", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var current = new List<Invoice>();
        var days1To30 = new List<Invoice>();
        var days31To60 = new List<Invoice>();
        var days61To90 = new List<Invoice>();
        var daysOver90 = new List<Invoice>();

        foreach (var invoice in unpaidInvoices)
        {
            if (!string.IsNullOrEmpty(invoice.DueDate) &&
                DateTime.TryParse(invoice.DueDate, out DateTime dueDate))
            {
                var daysPastDue = (currentDate - dueDate).Days;

                if (daysPastDue < 0)
                {
                    current.Add(invoice);
                }
                else if (daysPastDue <= 30)
                {
                    days1To30.Add(invoice);
                }
                else if (daysPastDue <= 60)
                {
                    days31To60.Add(invoice);
                }
                else if (daysPastDue <= 90)
                {
                    days61To90.Add(invoice);
                }
                else
                {
                    daysOver90.Add(invoice);
                }
            }
            else
            {
                // If no due date, treat as current
                current.Add(invoice);
            }
        }

        var totalOutstanding = unpaidInvoices.Sum(i => (long)i.Total);

        return new InvoiceAgingAnalysis
        {
            Current = CreateAgingBucket(current, totalOutstanding),
            Days1To30 = CreateAgingBucket(days1To30, totalOutstanding),
            Days31To60 = CreateAgingBucket(days31To60, totalOutstanding),
            Days61To90 = CreateAgingBucket(days61To90, totalOutstanding),
            DaysOver90 = CreateAgingBucket(daysOver90, totalOutstanding),
            TotalOutstanding = totalOutstanding
        };
    }

    /// <summary>
    /// Creates an aging bucket from a list of invoices.
    /// </summary>
    private AgingBucket CreateAgingBucket(List<Invoice> invoices, long totalOutstanding)
    {
        var count = invoices.Count;
        var amount = invoices.Sum(i => (long)i.Total);
        var percentage = totalOutstanding > 0 ? (decimal)amount / totalOutstanding * 100 : 0;

        return new AgingBucket
        {
            Count = count,
            Amount = amount,
            Percentage = percentage
        };
    }

    /// <summary>
    /// Generates customer invoice analysis and insights.
    /// </summary>
    private List<CustomerInvoiceStats> GenerateCustomerAnalysis(List<Invoice> invoices)
    {
        return invoices
            .GroupBy(i => i.CustomerId ?? "unknown")
            .Select(g =>
            {
                var customerInvoices = g.ToList();
                var totalAmount = customerInvoices.Sum(i => (long)i.Total);
                var paidInvoices = customerInvoices.Count(i =>
                    string.Equals(i.Status, "paid", StringComparison.OrdinalIgnoreCase));
                var unpaidAmount = customerInvoices
                    .Where(i => !string.Equals(i.Status, "paid", StringComparison.OrdinalIgnoreCase))
                    .Sum(i => (long)i.Total);

                var paymentRate = customerInvoices.Count > 0 ? (decimal)paidInvoices / customerInvoices.Count * 100 : 0;
                var averageAmount = customerInvoices.Count > 0 ? (decimal)totalAmount / customerInvoices.Count : 0;

                // Get the most recent invoice
                var mostRecentInvoice = customerInvoices
                    .Where(i => !string.IsNullOrEmpty(i.Created))
                    .OrderByDescending(i => DateTime.Parse(i.Created))
                    .FirstOrDefault();

                // Use first invoice for customer details (they should be consistent)
                var firstInvoice = customerInvoices.First();

                return new CustomerInvoiceStats
                {
                    CustomerId = g.Key,
                    CustomerName = firstInvoice.Customer != null
                        ? $"{firstInvoice.Customer.FirstName} {firstInvoice.Customer.LastName}".Trim()
                        : null,
                    CustomerEmail = firstInvoice.Customer?.Email,
                    CustomerCompany = firstInvoice.Customer?.Company,
                    InvoiceCount = customerInvoices.Count,
                    TotalAmount = totalAmount,
                    OutstandingAmount = unpaidAmount,
                    AverageAmount = averageAmount,
                    PaymentRate = paymentRate,
                    LastInvoice = mostRecentInvoice?.Created
                };
            })
            .OrderByDescending(c => c.TotalAmount)
            .Take(20)
            .ToList();
    }
}


