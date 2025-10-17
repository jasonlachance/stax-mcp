namespace StaxMcp.Core.Configuration;

/// <summary>
/// Application Insights configuration options
/// </summary>
public class ApplicationInsightsOptions
{
    public const string SectionName = "ApplicationInsights";

    /// <summary>
    /// Application Insights connection string
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// File path for connection string (Docker secrets support)
    /// </summary>
    public string? ConnectionStringFile { get; set; }

    /// <summary>
    /// Get connection string from file (Docker secrets) or configuration
    /// </summary>
    /// <returns>Connection string value or null</returns>
    public async Task<string?> GetConnectionStringAsync()
    {
        // For local development with Docker secrets
        if (!string.IsNullOrEmpty(ConnectionStringFile) && File.Exists(ConnectionStringFile))
        {
            return (await File.ReadAllTextAsync(ConnectionStringFile)).Trim();
        }

        // For Azure or direct configuration
        return ConnectionString;
    }
}
