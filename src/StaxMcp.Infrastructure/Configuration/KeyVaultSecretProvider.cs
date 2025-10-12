using Azure.Security.KeyVault.Secrets;
using Azure.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using StaxMcp.Core.Configuration;

namespace StaxMcp.Infrastructure.Configuration;

/// <summary>
/// Azure Key Vault implementation of ISecretProvider with time-based caching.
/// </summary>
public sealed class KeyVaultSecretProvider : ISecretProvider
{
    private readonly SecretClient _secretClient;
    private readonly IMemoryCache _cache;
    private readonly ILogger<KeyVaultSecretProvider> _logger;
    private static readonly TimeSpan CacheExpiration = TimeSpan.FromHours(1);
    private static readonly TimeSpan CredentialTimeout = TimeSpan.FromSeconds(90);

    public KeyVaultSecretProvider(
        string keyVaultUrl,
        IMemoryCache cache,
        ILogger<KeyVaultSecretProvider> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyVaultUrl);

        var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            Retry =
            {
                MaxRetries = 3,
                Delay = TimeSpan.FromSeconds(2),
                MaxDelay = TimeSpan.FromSeconds(10),
                NetworkTimeout = CredentialTimeout
            }
        });

        _secretClient = new SecretClient(new Uri(keyVaultUrl), credential);
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secretName);

        var cacheKey = $"secret:{secretName}";

        if (_cache.TryGetValue<string>(cacheKey, out var cachedValue))
        {
            _logger.LogDebug("Retrieved secret '{SecretName}' from cache", secretName);
            return cachedValue;
        }

        try
        {
            var secret = await _secretClient.GetSecretAsync(secretName, cancellationToken: cancellationToken);
            var value = secret.Value.Value;

            _cache.Set(cacheKey, value, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = CacheExpiration,
                Size = value.Length
            });

            _logger.LogInformation("Retrieved secret '{SecretName}' from Key Vault", secretName);
            return value;
        }
        catch (Azure.RequestFailedException ex) when (ex.Status == 404)
        {
            _logger.LogWarning("Secret '{SecretName}' not found in Key Vault", secretName);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving secret '{SecretName}' from Key Vault", secretName);
            throw;
        }
    }

    public async Task<Dictionary<string, string>> GetSecretsAsync(
        IEnumerable<string> secretNames,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(secretNames);

        var results = new Dictionary<string, string>();
        var tasks = secretNames.Select(async name =>
        {
            var value = await GetSecretAsync(name, cancellationToken);
            return (name, value);
        });

        var secretResults = await Task.WhenAll(tasks);

        foreach (var (name, value) in secretResults)
        {
            if (value != null)
            {
                results[name] = value;
            }
        }

        return results;
    }
}
