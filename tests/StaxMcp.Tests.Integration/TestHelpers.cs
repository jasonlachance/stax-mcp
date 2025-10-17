using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StaxMcp.Core.Configuration;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tests.Integration.Fixtures;

namespace StaxMcp.Tests.Integration;

/// <summary>
/// Helper class for setting up common test infrastructure
/// </summary>
public static class TestHelpers
{
    /// <summary>
    /// Creates a StaxApiClient configured for integration testing with WireMock
    /// </summary>
    public static IStaxApiClient CreateTestApiClient(
        WireMockServerFixture fixture,
        ILogger<StaxApiClient> logger)
    {
        var httpClient = new HttpClient { BaseAddress = new Uri(fixture.BaseUrl) };

        // Create test secret provider that returns a dummy API key
        var secretProvider = new TestSecretProvider();

        // Create test options
        var options = Options.Create(new StaxApiOptions
        {
            BaseUrl = fixture.BaseUrl,
            RequestTimeoutSeconds = 30,
            RateLimitPerMinute = 90
        });

        return new StaxApiClient(httpClient, secretProvider, options, logger);
    }

    /// <summary>
    /// Creates a MemoryDistributedCache for testing
    /// </summary>
    public static IDistributedCache CreateTestCache()
    {
        return new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
    }

    /// <summary>
    /// Test implementation of ISecretProvider that returns a dummy API key
    /// </summary>
    private class TestSecretProvider : ISecretProvider
    {
        public Task<string?> GetSecretAsync(string secretName, CancellationToken cancellationToken = default)
        {
            // Return dummy API key for testing
            return Task.FromResult<string?>("test_api_key_dummy");
        }

        public Task<Dictionary<string, string>> GetSecretsAsync(IEnumerable<string> secretNames, CancellationToken cancellationToken = default)
        {
            // Return dummy secrets for testing
            var secrets = secretNames.ToDictionary(name => name, name => "test_api_key_dummy");
            return Task.FromResult(secrets);
        }
    }
}
