using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Represents aggregated payment summary statistics and analytics.
/// </summary>
public sealed class PaymentSummaryResponse
{
    /// <summary>
    /// Overall payment statistics for the requested period.
    /// </summary>
    [JsonPropertyName("summary")]
    public PaymentSummary Summary { get; init; } = new();

    /// <summary>
    /// Payment method distribution statistics.
    /// </summary>
    [JsonPropertyName("payment_methods")]
    public List<PaymentMethodStats> PaymentMethods { get; init; } = new();

    /// <summary>
    /// Daily transaction volume breakdown.
    /// </summary>
    [JsonPropertyName("daily_breakdown")]
    public List<DailyPaymentStats> DailyBreakdown { get; init; } = new();

    /// <summary>
    /// Top customers by transaction volume.
    /// </summary>
    [JsonPropertyName("top_customers")]
    public List<CustomerPaymentStats> TopCustomers { get; init; } = new();
}

/// <summary>
/// Overall payment statistics summary.
/// </summary>
public sealed class PaymentSummary
{
    /// <summary>
    /// Total number of transactions in the period.
    /// </summary>
    [JsonPropertyName("total_transactions")]
    public int TotalTransactions { get; init; }

    /// <summary>
    /// Total transaction amount in cents.
    /// </summary>
    [JsonPropertyName("total_amount")]
    public long TotalAmount { get; init; }

    /// <summary>
    /// Average transaction amount in cents.
    /// </summary>
    [JsonPropertyName("average_amount")]
    public decimal AverageAmount { get; init; }

    /// <summary>
    /// Number of successful transactions.
    /// </summary>
    [JsonPropertyName("successful_transactions")]
    public int SuccessfulTransactions { get; init; }

    /// <summary>
    /// Number of failed transactions.
    /// </summary>
    [JsonPropertyName("failed_transactions")]
    public int FailedTransactions { get; init; }

    /// <summary>
    /// Success rate as a percentage (0-100).
    /// </summary>
    [JsonPropertyName("success_rate")]
    public decimal SuccessRate { get; init; }

    /// <summary>
    /// Total amount from successful transactions in cents.
    /// </summary>
    [JsonPropertyName("successful_amount")]
    public long SuccessfulAmount { get; init; }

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
/// Payment method distribution statistics.
/// </summary>
public sealed class PaymentMethodStats
{
    /// <summary>
    /// Payment method type (card, bank_account, etc.).
    /// </summary>
    [JsonPropertyName("method")]
    public string Method { get; init; } = string.Empty;

    /// <summary>
    /// Number of transactions for this payment method.
    /// </summary>
    [JsonPropertyName("transaction_count")]
    public int TransactionCount { get; init; }

    /// <summary>
    /// Total amount for this payment method in cents.
    /// </summary>
    [JsonPropertyName("total_amount")]
    public long TotalAmount { get; init; }

    /// <summary>
    /// Percentage of total transactions.
    /// </summary>
    [JsonPropertyName("percentage")]
    public decimal Percentage { get; init; }

    /// <summary>
    /// Average transaction amount for this method in cents.
    /// </summary>
    [JsonPropertyName("average_amount")]
    public decimal AverageAmount { get; init; }
}

/// <summary>
/// Daily payment statistics breakdown.
/// </summary>
public sealed class DailyPaymentStats
{
    /// <summary>
    /// Date (YYYY-MM-DD format).
    /// </summary>
    [JsonPropertyName("date")]
    public string Date { get; init; } = string.Empty;

    /// <summary>
    /// Number of transactions on this date.
    /// </summary>
    [JsonPropertyName("transaction_count")]
    public int TransactionCount { get; init; }

    /// <summary>
    /// Total amount on this date in cents.
    /// </summary>
    [JsonPropertyName("total_amount")]
    public long TotalAmount { get; init; }

    /// <summary>
    /// Number of successful transactions.
    /// </summary>
    [JsonPropertyName("successful_count")]
    public int SuccessfulCount { get; init; }

    /// <summary>
    /// Success rate for this date as percentage.
    /// </summary>
    [JsonPropertyName("success_rate")]
    public decimal SuccessRate { get; init; }
}

/// <summary>
/// Customer payment statistics.
/// </summary>
public sealed class CustomerPaymentStats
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
    /// Number of transactions for this customer.
    /// </summary>
    [JsonPropertyName("transaction_count")]
    public int TransactionCount { get; init; }

    /// <summary>
    /// Total amount for this customer in cents.
    /// </summary>
    [JsonPropertyName("total_amount")]
    public long TotalAmount { get; init; }

    /// <summary>
    /// Average transaction amount for this customer in cents.
    /// </summary>
    [JsonPropertyName("average_amount")]
    public decimal AverageAmount { get; init; }

    /// <summary>
    /// Most recent transaction date (ISO 8601).
    /// </summary>
    [JsonPropertyName("last_transaction")]
    public string? LastTransaction { get; init; }
}
