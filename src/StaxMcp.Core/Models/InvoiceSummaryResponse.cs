using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Represents aggregated invoice summary statistics and analytics.
/// </summary>
public sealed class InvoiceSummaryResponse
{
    /// <summary>
    /// Overall invoice statistics for the requested period.
    /// </summary>
    [JsonPropertyName("summary")]
    public InvoiceSummary Summary { get; init; } = new();

    /// <summary>
    /// Invoice status distribution statistics.
    /// </summary>
    [JsonPropertyName("status_distribution")]
    public List<InvoiceStatusStats> StatusDistribution { get; init; } = new();

    /// <summary>
    /// Daily invoice breakdown.
    /// </summary>
    [JsonPropertyName("daily_breakdown")]
    public List<DailyInvoiceStats> DailyBreakdown { get; init; } = new();

    /// <summary>
    /// Accounts receivable aging analysis.
    /// </summary>
    [JsonPropertyName("aging_analysis")]
    public InvoiceAgingAnalysis AgingAnalysis { get; init; } = new();

    /// <summary>
    /// Top customers by invoice value.
    /// </summary>
    [JsonPropertyName("top_customers")]
    public List<CustomerInvoiceStats> TopCustomers { get; init; } = new();
}

/// <summary>
/// Overall invoice statistics summary.
/// </summary>
public sealed class InvoiceSummary
{
    /// <summary>
    /// Total number of invoices in the period.
    /// </summary>
    [JsonPropertyName("total_invoices")]
    public int TotalInvoices { get; init; }

    /// <summary>
    /// Total invoice amount in cents.
    /// </summary>
    [JsonPropertyName("total_amount")]
    public long TotalAmount { get; init; }

    /// <summary>
    /// Average invoice amount in cents.
    /// </summary>
    [JsonPropertyName("average_amount")]
    public decimal AverageAmount { get; init; }

    /// <summary>
    /// Number of paid invoices.
    /// </summary>
    [JsonPropertyName("paid_invoices")]
    public int PaidInvoices { get; init; }

    /// <summary>
    /// Number of unpaid invoices.
    /// </summary>
    [JsonPropertyName("unpaid_invoices")]
    public int UnpaidInvoices { get; init; }

    /// <summary>
    /// Payment rate as a percentage (0-100).
    /// </summary>
    [JsonPropertyName("payment_rate")]
    public decimal PaymentRate { get; init; }

    /// <summary>
    /// Total amount from paid invoices in cents.
    /// </summary>
    [JsonPropertyName("paid_amount")]
    public long PaidAmount { get; init; }

    /// <summary>
    /// Total amount from unpaid invoices in cents.
    /// </summary>
    [JsonPropertyName("outstanding_amount")]
    public long OutstandingAmount { get; init; }

    /// <summary>
    /// Average days to payment for paid invoices.
    /// </summary>
    [JsonPropertyName("average_days_to_payment")]
    public decimal? AverageDaysToPayment { get; init; }

    /// <summary>
    /// Period start date (ISO 8601).
    /// </summary>
    [JsonPropertyName("period_start")]
    public string PeriodStart { get; init; } = string.Empty;

    /// <summary>
    /// Period end date (ISO 8601).
    /// </summary>
    [JsonPropertyName("period_end")]
    public string PeriodEnd { get; init; } = string.Empty;
}

/// <summary>
/// Invoice status distribution statistics.
/// </summary>
public sealed class InvoiceStatusStats
{
    /// <summary>
    /// Invoice status (draft, sent, viewed, paid, etc.).
    /// </summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// Number of invoices with this status.
    /// </summary>
    [JsonPropertyName("invoice_count")]
    public int InvoiceCount { get; init; }

    /// <summary>
    /// Total amount for invoices with this status in cents.
    /// </summary>
    [JsonPropertyName("total_amount")]
    public long TotalAmount { get; init; }

    /// <summary>
    /// Percentage of total invoices.
    /// </summary>
    [JsonPropertyName("percentage")]
    public decimal Percentage { get; init; }

    /// <summary>
    /// Average amount for invoices with this status in cents.
    /// </summary>
    [JsonPropertyName("average_amount")]
    public decimal AverageAmount { get; init; }
}

/// <summary>
/// Daily invoice statistics breakdown.
/// </summary>
public sealed class DailyInvoiceStats
{
    /// <summary>
    /// Date (YYYY-MM-DD format).
    /// </summary>
    [JsonPropertyName("date")]
    public string Date { get; init; } = string.Empty;

    /// <summary>
    /// Number of invoices created on this date.
    /// </summary>
    [JsonPropertyName("invoices_created")]
    public int InvoicesCreated { get; init; }

    /// <summary>
    /// Number of invoices paid on this date.
    /// </summary>
    [JsonPropertyName("invoices_paid")]
    public int InvoicesPaid { get; init; }

    /// <summary>
    /// Total amount of invoices created on this date in cents.
    /// </summary>
    [JsonPropertyName("created_amount")]
    public long CreatedAmount { get; init; }

    /// <summary>
    /// Total amount of invoices paid on this date in cents.
    /// </summary>
    [JsonPropertyName("paid_amount")]
    public long PaidAmount { get; init; }
}

/// <summary>
/// Accounts receivable aging analysis.
/// </summary>
public sealed class InvoiceAgingAnalysis
{
    /// <summary>
    /// Invoices that are current (not yet due).
    /// </summary>
    [JsonPropertyName("current")]
    public AgingBucket Current { get; init; } = new();

    /// <summary>
    /// Invoices that are 1-30 days overdue.
    /// </summary>
    [JsonPropertyName("days_1_30")]
    public AgingBucket Days1To30 { get; init; } = new();

    /// <summary>
    /// Invoices that are 31-60 days overdue.
    /// </summary>
    [JsonPropertyName("days_31_60")]
    public AgingBucket Days31To60 { get; init; } = new();

    /// <summary>
    /// Invoices that are 61-90 days overdue.
    /// </summary>
    [JsonPropertyName("days_61_90")]
    public AgingBucket Days61To90 { get; init; } = new();

    /// <summary>
    /// Invoices that are over 90 days overdue.
    /// </summary>
    [JsonPropertyName("days_over_90")]
    public AgingBucket DaysOver90 { get; init; } = new();

    /// <summary>
    /// Total outstanding amount across all aging buckets.
    /// </summary>
    [JsonPropertyName("total_outstanding")]
    public long TotalOutstanding { get; init; }
}

/// <summary>
/// Aging bucket for accounts receivable analysis.
/// </summary>
public sealed class AgingBucket
{
    /// <summary>
    /// Number of invoices in this aging bucket.
    /// </summary>
    [JsonPropertyName("count")]
    public int Count { get; init; }

    /// <summary>
    /// Total amount in this aging bucket in cents.
    /// </summary>
    [JsonPropertyName("amount")]
    public long Amount { get; init; }

    /// <summary>
    /// Percentage of total outstanding amount.
    /// </summary>
    [JsonPropertyName("percentage")]
    public decimal Percentage { get; init; }
}

/// <summary>
/// Customer invoice statistics.
/// </summary>
public sealed class CustomerInvoiceStats
{
    /// <summary>
    /// Customer ID.
    /// </summary>
    [JsonPropertyName("customer_id")]
    public string CustomerId { get; init; } = string.Empty;

    /// <summary>
    /// Customer name (if available).
    /// </summary>
    [JsonPropertyName("customer_name")]
    public string? CustomerName { get; init; }

    /// <summary>
    /// Customer email (if available).
    /// </summary>
    [JsonPropertyName("customer_email")]
    public string? CustomerEmail { get; init; }

    /// <summary>
    /// Customer company (if available).
    /// </summary>
    [JsonPropertyName("customer_company")]
    public string? CustomerCompany { get; init; }

    /// <summary>
    /// Number of invoices for this customer.
    /// </summary>
    [JsonPropertyName("invoice_count")]
    public int InvoiceCount { get; init; }

    /// <summary>
    /// Total amount for this customer in cents.
    /// </summary>
    [JsonPropertyName("total_amount")]
    public long TotalAmount { get; init; }

    /// <summary>
    /// Outstanding amount for this customer in cents.
    /// </summary>
    [JsonPropertyName("outstanding_amount")]
    public long OutstandingAmount { get; init; }

    /// <summary>
    /// Average invoice amount for this customer in cents.
    /// </summary>
    [JsonPropertyName("average_amount")]
    public decimal AverageAmount { get; init; }

    /// <summary>
    /// Payment rate for this customer as percentage.
    /// </summary>
    [JsonPropertyName("payment_rate")]
    public decimal PaymentRate { get; init; }

    /// <summary>
    /// Most recent invoice date (ISO 8601).
    /// </summary>
    [JsonPropertyName("last_invoice")]
    public string? LastInvoice { get; init; }
}
