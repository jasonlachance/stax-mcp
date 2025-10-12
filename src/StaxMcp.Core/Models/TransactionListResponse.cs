using System.Text.Json.Serialization;

namespace StaxMcp.Core.Models;

/// <summary>
/// Paginated response containing a list of transactions.
/// </summary>
public sealed class TransactionListResponse
{
    /// <summary>
    /// List of transactions for the current page.
    /// </summary>
    [JsonPropertyName("data")]
    public List<Transaction> Data { get; init; } = new();

    /// <summary>
    /// Pagination metadata.
    /// </summary>
    [JsonPropertyName("pagination")]
    public PaginationInfo? Pagination { get; init; }
}

/// <summary>
/// Pagination information for list responses.
/// </summary>
public sealed class PaginationInfo
{
    /// <summary>
    /// Total number of items across all pages.
    /// </summary>
    [JsonPropertyName("total")]
    public int Total { get; init; }

    /// <summary>
    /// Number of items per page.
    /// </summary>
    [JsonPropertyName("per_page")]
    public int PerPage { get; init; }

    /// <summary>
    /// Current page number (1-indexed).
    /// </summary>
    [JsonPropertyName("current_page")]
    public int CurrentPage { get; init; }

    /// <summary>
    /// Total number of pages.
    /// </summary>
    [JsonPropertyName("total_pages")]
    public int TotalPages { get; init; }

    /// <summary>
    /// Whether there is a next page available.
    /// </summary>
    [JsonPropertyName("has_next")]
    public bool HasNext { get; init; }

    /// <summary>
    /// Whether there is a previous page available.
    /// </summary>
    [JsonPropertyName("has_previous")]
    public bool HasPrevious { get; init; }
}
