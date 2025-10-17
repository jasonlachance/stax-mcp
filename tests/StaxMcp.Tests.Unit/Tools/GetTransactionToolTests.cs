using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Transactions;
using System.Text;
using System.Text.Json;
using Xunit;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class GetTransactionToolTests
{
    private readonly Mock<IStaxApiClient> _mockApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetTransactionTool>> _mockLogger;
    private readonly GetTransactionTool _tool;

    public GetTransactionToolTests()
    {
        _mockApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetTransactionTool>>();
        _tool = new GetTransactionTool(_mockApiClient.Object, _mockCache.Object, _mockLogger.Object);
    }

    #region Happy Path Tests

    [Fact]
    public async Task GetTransactionAsync_WithValidId_ReturnsTransaction()
    {
        // Arrange
        var transactionId = "txn_test123";
        var transaction = CreateSampleTransaction(transactionId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Transaction?>(
                $"/transaction/{transactionId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        Assert.NotNull(result);
        var deserializedResult = JsonSerializer.Deserialize<Transaction>(result);
        Assert.NotNull(deserializedResult);
        Assert.Equal(transactionId, deserializedResult.Id);
        Assert.Equal("approved", deserializedResult.Status);
    }

    [Fact]
    public async Task GetTransactionAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var transactionId = "txn_cached123";
        var transaction = CreateSampleTransaction(transactionId);
        var cachedJson = JsonSerializer.Serialize(transaction);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        Assert.NotNull(result);
        Assert.Contains(transactionId, result);

        // Verify API was NOT called
        _mockApiClient.Verify(x => x.GetAsync<Transaction?>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never,
            "Should not call API when cached data exists");
    }

    [Fact]
    public async Task GetTransactionAsync_AfterFetching_CachesResult()
    {
        // Arrange
        var transactionId = "txn_cache_test";
        var transaction = CreateSampleTransaction(transactionId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Transaction?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        await _tool.GetTransactionAsync(transactionId);

        // Assert
        _mockCache.Verify(x => x.SetAsync(
            It.IsAny<string>(),
            It.IsAny<byte[]>(),
            It.IsAny<DistributedCacheEntryOptions>(),
            It.IsAny<CancellationToken>()), Times.Once,
            "Should cache successful response");
    }

    #endregion

    #region Validation Tests

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetTransactionAsync_WithInvalidId_ReturnsError(string? transactionId)
    {
        // Act
        var result = await _tool.GetTransactionAsync(transactionId!);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);
    }

    #endregion

    #region Error Handling Tests

    [Fact]
    public async Task GetTransactionAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var transactionId = "txn_notfound";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Transaction?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Transaction?)null);

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        Assert.Contains("NOT_FOUND", result);
        Assert.Contains(transactionId, result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var transactionId = "txn_auth_fail";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Transaction?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        Assert.Contains("UNAUTHORIZED", result);
        Assert.Contains("Authentication failed", result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        var transactionId = "txn_rate_limit";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Transaction?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        Assert.Contains("RATE_LIMIT_EXCEEDED", result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenApiThrowsException_ReturnsInternalError()
    {
        // Arrange
        var transactionId = "txn_error";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Transaction?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Network error"));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        Assert.Contains("INTERNAL_ERROR", result);
        Assert.Contains("Network error", result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenCacheThrows_StillFetchesFromApi()
    {
        // Arrange
        var transactionId = "txn_cache_fail";
        var transaction = CreateSampleTransaction(transactionId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Cache unavailable"));

        _mockApiClient.Setup(x => x.GetAsync<Transaction?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        Assert.NotNull(result);
        Assert.Contains(transactionId, result);
    }

    #endregion

    #region Helper Methods

    private static Transaction CreateSampleTransaction(string id) =>
        TestDataBuilder.CreateSampleTransaction(id);

    #endregion
}
