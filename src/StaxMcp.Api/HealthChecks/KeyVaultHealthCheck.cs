using Microsoft.Extensions.Diagnostics.HealthChecks;
using StaxMcp.Core.Configuration;

namespace StaxMcp.Api.HealthChecks;

/// <summary>
/// Health check that verifies Azure Key Vault connectivity.
/// </summary>
public class KeyVaultHealthCheck : IHealthCheck
{
    private readonly ISecretProvider _secretProvider;
    private readonly ILogger<KeyVaultHealthCheck> _logger;

    public KeyVaultHealthCheck(ISecretProvider secretProvider, ILogger<KeyVaultHealthCheck> logger)
    {
        _secretProvider = secretProvider ?? throw new ArgumentNullException(nameof(secretProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Test connectivity by attempting to retrieve the Stax API key
            // This validates both Key Vault access and that the required secret exists
            var apiKey = await _secretProvider.GetSecretAsync("StaxApiKey", cancellationToken);

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _logger.LogWarning("Key Vault health check: StaxApiKey secret is empty or missing");
                return HealthCheckResult.Degraded("Key Vault is accessible but StaxApiKey secret is empty or missing");
            }

            return HealthCheckResult.Healthy("Key Vault is accessible and StaxApiKey secret is available");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Key Vault health check failed");
            return HealthCheckResult.Unhealthy("Key Vault is not accessible", ex);
        }
    }
}
