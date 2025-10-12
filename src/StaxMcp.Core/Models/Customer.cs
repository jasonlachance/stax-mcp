using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Represents a Stax customer.
/// </summary>
public sealed class Customer
{
    /// <summary>
    /// Unique identifier for the customer.
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Customer's first name.
    /// </summary>
    [JsonPropertyName("firstname")]
    public string? FirstName { get; init; }

    /// <summary>
    /// Customer's last name.
    /// </summary>
    [JsonPropertyName("lastname")]
    public string? LastName { get; init; }

    /// <summary>
    /// Customer's email address.
    /// </summary>
    [JsonPropertyName("email")]
    public string? Email { get; init; }

    /// <summary>
    /// Customer's company name.
    /// </summary>
    [JsonPropertyName("company")]
    public string? Company { get; init; }

    /// <summary>
    /// Customer's phone number.
    /// </summary>
    [JsonPropertyName("phone")]
    public string? Phone { get; init; }

    /// <summary>
    /// ISO 8601 timestamp when the customer was created.
    /// </summary>
    [JsonPropertyName("created")]
    public string Created { get; init; } = string.Empty;

    /// <summary>
    /// ISO 8601 timestamp when the customer was last updated.
    /// </summary>
    [JsonPropertyName("updated")]
    public string? Updated { get; init; }

    /// <summary>
    /// Customer's address information.
    /// </summary>
    [JsonPropertyName("address")]
    public CustomerAddress? Address { get; init; }

    /// <summary>
    /// Customer metadata.
    /// </summary>
    [JsonPropertyName("meta")]
    public CustomerMetadata? Meta { get; init; }
}

/// <summary>
/// Customer address information.
/// </summary>
public sealed class CustomerAddress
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
/// Customer metadata.
/// </summary>
public sealed class CustomerMetadata
{
    [JsonPropertyName("reference")]
    public string? Reference { get; init; }

    [JsonPropertyName("notes")]
    public string? Notes { get; init; }
}
