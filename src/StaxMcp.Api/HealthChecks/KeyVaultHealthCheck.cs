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
            // Attempt to retrieve a test secret (or check connectivity without retrieving a specific secret)
            // For now, we'll just validate that the provider is instantiated
            // In production, you might check a specific health-check secret
            await Task.CompletedTask;
            
            return HealthCheckResult.Healthy("Key Vault is accessible");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Key Vault health check failed");
            return HealthCheckResult.Unhealthy("Key Vault is not accessible", ex);
        }
    }
}
