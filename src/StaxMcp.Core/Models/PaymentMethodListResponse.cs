using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Paginated response containing a list of payment methods.
/// </summary>
public sealed class PaymentMethodListResponse
{
    /// <summary>
    /// List of payment methods for the current page.
    /// </summary>
    [JsonPropertyName("data")]
    public List<PaymentMethod> Data { get; init; } = new();

    /// <summary>
    /// Pagination metadata.
    /// </summary>
    [JsonPropertyName("pagination")]
    public PaginationInfo? Pagination { get; init; }
}
