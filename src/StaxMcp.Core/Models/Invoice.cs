using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Represents a Stax invoice.
/// </summary>
public sealed class Invoice
{
    /// <summary>
    /// Unique identifier for the invoice.
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Customer ID associated with the invoice.
    /// </summary>
    [JsonPropertyName("customer_id")]
    public string CustomerId { get; init; } = string.Empty;

    /// <summary>
    /// Total invoice amount in cents.
    /// </summary>
    [JsonPropertyName("total")]
    public int Total { get; init; }

    /// <summary>
    /// Subtotal amount in cents (before tax and discounts).
    /// </summary>
    [JsonPropertyName("subtotal")]
    public int Subtotal { get; init; }

    /// <summary>
    /// Tax amount in cents.
    /// </summary>
    [JsonPropertyName("tax")]
    public int Tax { get; init; }

    /// <summary>
    /// Invoice status (draft, sent, viewed, paid, partially_applied, attempted, deleted).
    /// </summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// ISO 8601 timestamp when the invoice was created.
    /// </summary>
    [JsonPropertyName("created")]
    public string Created { get; init; } = string.Empty;

    /// <summary>
    /// ISO 8601 timestamp when the invoice is due.
    /// </summary>
    [JsonPropertyName("due_date")]
    public string? DueDate { get; init; }

    /// <summary>
    /// ISO 8601 timestamp when the invoice was sent.
    /// </summary>
    [JsonPropertyName("sent_at")]
    public string? SentAt { get; init; }

    /// <summary>
    /// ISO 8601 timestamp when the invoice was viewed by customer.
    /// </summary>
    [JsonPropertyName("viewed_at")]
    public string? ViewedAt { get; init; }

    /// <summary>
    /// ISO 8601 timestamp when the invoice was paid.
    /// </summary>
    [JsonPropertyName("paid_at")]
    public string? PaidAt { get; init; }

    /// <summary>
    /// Invoice memo/notes.
    /// </summary>
    [JsonPropertyName("memo")]
    public string? Memo { get; init; }

    /// <summary>
    /// Hosted invoice URL.
    /// </summary>
    [JsonPropertyName("url")]
    public string? Url { get; init; }

    /// <summary>
    /// Customer information.
    /// </summary>
    [JsonPropertyName("customer")]
    public InvoiceCustomerInfo? Customer { get; init; }

    /// <summary>
    /// Line items for the invoice.
    /// </summary>
    [JsonPropertyName("items")]
    public List<InvoiceItem>? Items { get; init; }

    /// <summary>
    /// Invoice metadata.
    /// </summary>
    [JsonPropertyName("meta")]
    public InvoiceMetadata? Meta { get; init; }
}

/// <summary>
/// Customer information for an invoice.
/// </summary>
public sealed class InvoiceCustomerInfo
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("firstname")]
    public string? FirstName { get; init; }

    [JsonPropertyName("lastname")]
    public string? LastName { get; init; }

    [JsonPropertyName("email")]
    public string? Email { get; init; }

    [JsonPropertyName("company")]
    public string? Company { get; init; }
}

/// <summary>
/// Line item for an invoice.
/// </summary>
public sealed class InvoiceItem
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    [JsonPropertyName("quantity")]
    public int Quantity { get; init; }

    [JsonPropertyName("unit_price")]
    public int UnitPrice { get; init; }

    [JsonPropertyName("total")]
    public int Total { get; init; }
}

/// <summary>
/// Invoice metadata.
/// </summary>
public sealed class InvoiceMetadata
{
    [JsonPropertyName("reference")]
    public string? Reference { get; init; }

    [JsonPropertyName("tax_rate")]
    public decimal? TaxRate { get; init; }
}
