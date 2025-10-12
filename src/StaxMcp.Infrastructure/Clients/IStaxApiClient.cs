namespace StaxMcp.Infrastructure.Clients;

/// <summary>
/// Interface for Stax API client - Read-only operations only
/// </summary>
public interface IStaxApiClient
{
    /// <summary>
    /// Execute a GET request to the Stax API
    /// </summary>
    /// <typeparam name="T">Response type</typeparam>
    /// <param name="endpoint">API endpoint (e.g., "/transaction/{id}")</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Deserialized response</returns>
    Task<T> GetAsync<T>(string endpoint, CancellationToken cancellationToken = default);

    /// <summary>
    /// Execute a GET request with query parameters
    /// </summary>
    /// <typeparam name="T">Response type</typeparam>
    /// <param name="endpoint">API endpoint</param>
    /// <param name="queryParams">Query parameters as dictionary</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Deserialized response</returns>
    Task<T> GetAsync<T>(
        string endpoint,
        IDictionary<string, string> queryParams,
        CancellationToken cancellationToken = default);
}
