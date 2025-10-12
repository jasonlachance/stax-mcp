using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Paginated response containing a list of invoices.
/// </summary>
public sealed class InvoiceListResponse
{
    /// <summary>
    /// List of invoices for the current page.
    /// </summary>
    [JsonPropertyName("data")]
    public List<Invoice> Data { get; init; } = new();

    /// <summary>
    /// Pagination metadata.
    /// </summary>
    [JsonPropertyName("pagination")]
    public PaginationInfo? Pagination { get; init; }
}
