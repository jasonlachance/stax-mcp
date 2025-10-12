using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Represents a Stax payment method.
/// </summary>
public sealed class PaymentMethod
{
    /// <summary>
    /// Unique identifier for the payment method.
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Customer ID associated with this payment method.
    /// </summary>
    [JsonPropertyName("customer_id")]
    public string? CustomerId { get; init; }

    /// <summary>
    /// Payment method type (card, bank, etc.).
    /// </summary>
    [JsonPropertyName("method")]
    public string? Method { get; init; }

    /// <summary>
    /// Person or company name on the payment method.
    /// </summary>
    [JsonPropertyName("person_name")]
    public string? PersonName { get; init; }

    /// <summary>
    /// Card type (visa, mastercard, amex, discover, etc.).
    /// </summary>
    [JsonPropertyName("card_type")]
    public string? CardType { get; init; }

    /// <summary>
    /// Last four digits of the card or account number.
    /// </summary>
    [JsonPropertyName("last_four")]
    public string? LastFour { get; init; }

    /// <summary>
    /// Card expiration month (MM format).
    /// </summary>
    [JsonPropertyName("card_exp_month")]
    public string? CardExpMonth { get; init; }

    /// <summary>
    /// Card expiration year (YYYY format).
    /// </summary>
    [JsonPropertyName("card_exp_year")]
    public string? CardExpYear { get; init; }

    /// <summary>
    /// Bank name (for bank account payment methods).
    /// </summary>
    [JsonPropertyName("bank_name")]
    public string? BankName { get; init; }

    /// <summary>
    /// Bank account type (checking, savings).
    /// </summary>
    [JsonPropertyName("bank_type")]
    public string? BankType { get; init; }

    /// <summary>
    /// Billing address information.
    /// </summary>
    [JsonPropertyName("address")]
    public PaymentMethodAddress? Address { get; init; }

    /// <summary>
    /// Whether this is the default payment method for the customer.
    /// </summary>
    [JsonPropertyName("is_default")]
    public bool? IsDefault { get; init; }

    /// <summary>
    /// ISO 8601 timestamp when the payment method was created.
    /// </summary>
    [JsonPropertyName("created")]
    public string Created { get; init; } = string.Empty;

    /// <summary>
    /// ISO 8601 timestamp when the payment method was last updated.
    /// </summary>
    [JsonPropertyName("updated")]
    public string? Updated { get; init; }

    /// <summary>
    /// Payment method metadata.
    /// </summary>
    [JsonPropertyName("meta")]
    public PaymentMethodMetadata? Meta { get; init; }
}

/// <summary>
/// Billing address for a payment method.
/// </summary>
public sealed class PaymentMethodAddress
{
    [JsonPropertyName("street1")]
    public string? Street1 { get; init; }

    [JsonPropertyName("street2")]
    public string? Street2 { get; init; }

    [JsonPropertyName("city")]
    public string? City { get; init; }

    [JsonPropertyName("state")]
    public string? State { get; init; }

    [JsonPropertyName("zip")]
    public string? Zip { get; init; }

    [JsonPropertyName("country")]
    public string? Country { get; init; }
}

/// <summary>
/// Payment method metadata.
/// </summary>
public sealed class PaymentMethodMetadata
{
    [JsonPropertyName("reference")]
    public string? Reference { get; init; }

    [JsonPropertyName("notes")]
    public string? Notes { get; init; }
}
