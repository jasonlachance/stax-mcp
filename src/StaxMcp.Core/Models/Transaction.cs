using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Represents a Stax payment transaction.
/// </summary>
public sealed class Transaction
{
    /// <summary>
    /// Unique identifier for the transaction.
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Total transaction amount in cents.
    /// </summary>
    [JsonPropertyName("total")]
    public int Total { get; init; }

    /// <summary>
    /// Transaction status (approved, declined, pending, etc.).
    /// </summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// ISO 8601 timestamp when the transaction was created.
    /// </summary>
    [JsonPropertyName("created")]
    public string Created { get; init; } = string.Empty;

    /// <summary>
    /// Customer information.
    /// </summary>
    [JsonPropertyName("customer")]
    public CustomerInfo? Customer { get; init; }

    /// <summary>
    /// Payment method information.
    /// </summary>
    [JsonPropertyName("payment_method")]
    public TransactionPaymentMethod? PaymentMethod { get; init; }

    /// <summary>
    /// Transaction metadata.
    /// </summary>
    [JsonPropertyName("meta")]
    public TransactionMetadata? Meta { get; init; }
}

/// <summary>
/// Customer information for a transaction.
/// </summary>
public sealed class CustomerInfo
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("firstname")]
    public string? FirstName { get; init; }

    [JsonPropertyName("lastname")]
    public string? LastName { get; init; }

    [JsonPropertyName("email")]
    public string? Email { get; init; }
}

/// <summary>
/// Payment method information for a transaction.
/// </summary>
public sealed class TransactionPaymentMethod
{
    [JsonPropertyName("method")]
    public string? Type { get; init; }

    [JsonPropertyName("card_type")]
    public string? CardType { get; init; }

    [JsonPropertyName("lastfour")]
    public string? LastFour { get; init; }
}

/// <summary>
/// Transaction metadata.
/// </summary>
public sealed class TransactionMetadata
{
    [JsonPropertyName("reference")]
    public string? Reference { get; init; }

    [JsonPropertyName("tax")]
    public int? Tax { get; init; }

    [JsonPropertyName("subtotal")]
    public int? Subtotal { get; init; }
}
