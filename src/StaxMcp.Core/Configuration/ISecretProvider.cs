namespace StaxMcp.Core.Configuration;

/// <summary>
/// Provides access to application secrets stored in Azure Key Vault.
/// </summary>
public interface ISecretProvider
{
    /// <summary>
    /// Retrieves a secret value from Key Vault.
    /// </summary>
    /// <param name="secretName">The name of the secret to retrieve.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The secret value, or null if the secret does not exist.</returns>
    Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves multiple secrets in a single operation.
    /// </summary>
    /// <param name="secretNames">The names of the secrets to retrieve.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A dictionary of secret names to values. Missing secrets will not be included.</returns>
    Task<Dictionary<string, string>> GetSecretsAsync(IEnumerable<string> secretNames, CancellationToken cancellationToken = default);
}
