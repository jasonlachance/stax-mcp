using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using StaxMcp.Core.Configuration;
using StaxMcp.Infrastructure.Clients;

namespace StaxMcp.Api.HealthChecks;

/// <summary>
/// Health check that verifies Azure Key Vault connectivity.
/// </summary>
public class KeyVaultHealthCheck : IHealthCheck
{
    private readonly ISecretProvider _secretProvider;
    private readonly ILogger<KeyVaultHealthCheck> _logger;
    private readonly string _apiKeySecretName;

    public KeyVaultHealthCheck(
        ISecretProvider secretProvider,
        IOptions<StaxApiOptions> staxOptions,
        ILogger<KeyVaultHealthCheck> logger)
    {
        _secretProvider = secretProvider ?? throw new ArgumentNullException(nameof(secretProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _apiKeySecretName = staxOptions?.Value?.ApiKeySecretName ?? "stax-readonly-api-key";
    }    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Test connectivity by attempting to retrieve the Stax API key
            // This validates both Key Vault access and that the required secret exists
            var apiKey = await _secretProvider.GetSecretAsync(_apiKeySecretName, cancellationToken);

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _logger.LogWarning("Key Vault health check: {SecretName} secret is empty or missing", _apiKeySecretName);
                return HealthCheckResult.Degraded($"Key Vault is accessible but {_apiKeySecretName} secret is empty or missing");
            }

            return HealthCheckResult.Healthy($"Key Vault is accessible and {_apiKeySecretName} secret is available");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Key Vault health check failed");
            return HealthCheckResult.Unhealthy("Key Vault is not accessible", ex);
        }
    }
}
