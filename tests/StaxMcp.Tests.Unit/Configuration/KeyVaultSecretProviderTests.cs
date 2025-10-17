using Azure;
using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Infrastructure.Configuration;
using FluentAssertions;

namespace StaxMcp.Tests.Unit.Configuration;

public sealed class KeyVaultSecretProviderTests
{
    private readonly Mock<IMemoryCache> _mockCache;
    private readonly Mock<ILogger<KeyVaultSecretProvider>> _mockLogger;

    public KeyVaultSecretProviderTests()
    {
        _mockCache = new Mock<IMemoryCache>();
        _mockLogger = new Mock<ILogger<KeyVaultSecretProvider>>();
    }

    [Fact]
    public void Constructor_WithNullKeyVaultUrl_ThrowsArgumentException()
    {
        // Act
        var act = () => new KeyVaultSecretProvider(null!, _mockCache.Object, _mockLogger.Object);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_WithEmptyKeyVaultUrl_ThrowsArgumentException()
    {
        // Act
        var act = () => new KeyVaultSecretProvider("", _mockCache.Object, _mockLogger.Object);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_WithNullCache_ThrowsArgumentNullException()
    {
        // Act
        var act = () => new KeyVaultSecretProvider("https://test.vault.azure.net", null!, _mockLogger.Object);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("cache");
    }

    [Fact]
    public void Constructor_WithNullLogger_ThrowsArgumentNullException()
    {
        // Act
        var act = () => new KeyVaultSecretProvider("https://test.vault.azure.net", _mockCache.Object, null!);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("logger");
    }

    [Fact]
    public async Task GetSecretAsync_WithNullSecretName_ThrowsArgumentException()
    {
        // Arrange
        var provider = new KeyVaultSecretProvider("https://test.vault.azure.net", _mockCache.Object, _mockLogger.Object);

        // Act
        var act = async () => await provider.GetSecretAsync(null!);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task GetSecretAsync_WithEmptySecretName_ThrowsArgumentException()
    {
        // Arrange
        var provider = new KeyVaultSecretProvider("https://test.vault.azure.net", _mockCache.Object, _mockLogger.Object);

        // Act
        var act = async () => await provider.GetSecretAsync("");

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task GetSecretsAsync_WithNullSecretNames_ThrowsArgumentNullException()
    {
        // Arrange
        var provider = new KeyVaultSecretProvider("https://test.vault.azure.net", _mockCache.Object, _mockLogger.Object);

        // Act
        var act = async () => await provider.GetSecretsAsync(null!);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
    }
}
