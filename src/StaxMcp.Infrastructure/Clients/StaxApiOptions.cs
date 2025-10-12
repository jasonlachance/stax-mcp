namespace StaxMcp.Infrastructure.Clients;

/// <summary>
/// Stax API configuration options
/// </summary>
public class StaxApiOptions
{
    public const string SectionName = "Stax";

    /// <summary>
    /// Stax API base URL (production or sandbox)
    /// Production: https://apiprod.fattlabs.com
    /// Sandbox: https://apisandbox.fattlabs.com
    /// </summary>
    public string BaseUrl { get; set; } = "https://apiprod.fattlabs.com";

    /// <summary>
    /// Whether to use sandbox environment
    /// </summary>
    public bool UseSandbox { get; set; } = false;

    /// <summary>
    /// Rate limit per minute (default 90 to stay under Stax's 100 limit)
    /// </summary>
    public int RateLimitPerMinute { get; set; } = 90;

    /// <summary>
    /// Request timeout in seconds
    /// </summary>
    public int RequestTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Azure Key Vault secret name for API key
    /// </summary>
    public string ApiKeySecretName { get; set; } = "stax-readonly-api-key";
}
