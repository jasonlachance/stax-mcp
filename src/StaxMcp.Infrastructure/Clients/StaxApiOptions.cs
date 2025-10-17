using StaxMcp.Core.Configuration;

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

    /// <summary>
    /// File path for API key (Docker secrets support)
    /// </summary>
    public string? ApiKeyFile { get; set; }

    /// <summary>
    /// Get API key from file (Docker secrets) or Key Vault
    /// </summary>
    /// <param name="secretProvider">Secret provider for Key Vault access</param>
    /// <returns>API key value</returns>
    public async Task<string> GetApiKeyAsync(ISecretProvider secretProvider)
    {
        ArgumentNullException.ThrowIfNull(secretProvider);

        // For local development with Docker secrets
        if (!string.IsNullOrEmpty(ApiKeyFile) && File.Exists(ApiKeyFile))
        {
            var apiKey = (await File.ReadAllTextAsync(ApiKeyFile)).Trim();
            if (string.IsNullOrEmpty(apiKey))
            {
                throw new InvalidOperationException($"API key file '{ApiKeyFile}' is empty");
            }
            return apiKey;
        }

        // For Azure with Key Vault
        var secret = await secretProvider.GetSecretAsync(ApiKeySecretName);
        if (string.IsNullOrEmpty(secret))
        {
            throw new InvalidOperationException($"Failed to retrieve API key from Key Vault secret '{ApiKeySecretName}'");
        }
        return secret;
    }
}
