using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Core.Models;
using StaxMcp.Tools.Transactions;
using Xunit;

namespace StaxMcp.Tests.Unit.Tools;

public class GetTransactionToolTests
{
    private readonly Mock<IStaxApiClient> _mockStaxApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetTransactionTool>> _mockLogger;
    private readonly GetTransactionTool _tool;

    public GetTransactionToolTests()
    {
        _mockStaxApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetTransactionTool>>();

        _tool = new GetTransactionTool(
            _mockStaxApiClient.Object,
            _mockCache.Object,
            _mockLogger.Object);
    }

    [Fact]
    public async Task GetTransactionAsync_WithValidId_ReturnsTransactionData()
    {
        // Arrange
        var transactionId = "txn_test_12345";
        var expectedTransaction = new Transaction
        {
            Id = transactionId,
            Total = 1999,
            Status = "captured",
            Created = DateTime.UtcNow.ToString("o"),
            Customer = new CustomerInfo
            {
                Id = "cust_123",
                FirstName = "John",
                LastName = "Doe",
                Email = "john.doe@example.com"
            },
            PaymentMethod = new TransactionPaymentMethod
            {
                Type = "card",
                CardType = "visa",
                LastFour = "4242"
            }
        };

        // Mock cache miss (returns null)
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API success
        _mockStaxApiClient.Setup(x => x.GetAsync<Transaction>(
                $"/transaction/{transactionId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedTransaction);

        // Mock cache set
        _mockCache.Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.GetTransactionAsync(transactionId, CancellationToken.None);

        // Assert
        Assert.Contains(transactionId, result);
        Assert.Contains("captured", result);

        var transaction = JsonSerializer.Deserialize<Transaction>(result);
        Assert.NotNull(transaction);
        Assert.Equal(transactionId, transaction.Id);
        Assert.Equal(1999, transaction.Total);
        Assert.Equal("captured", transaction.Status);

        // Verify cache was set
        _mockCache.Verify(x => x.SetAsync(
            $"transaction:{transactionId}",
            It.IsAny<byte[]>(),
            It.IsAny<DistributedCacheEntryOptions>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetTransactionAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var transactionId = "txn_cached_12345";
        var cachedTransaction = new Transaction
        {
            Id = transactionId,
            Total = 2999,
            Status = "approved",
            Created = DateTime.UtcNow.ToString("o")
        };
        var cachedJson = JsonSerializer.Serialize(cachedTransaction);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        // Mock cache hit
        _mockCache.Setup(x => x.GetAsync(
                $"transaction:{transactionId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.GetTransactionAsync(transactionId, CancellationToken.None);

        // Assert
        Assert.Contains(transactionId, result);
        Assert.Contains("approved", result);

        // Verify API was not called
        _mockStaxApiClient.Verify(x => x.GetAsync<Transaction>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetTransactionAsync_WithEmptyId_ReturnsValidationError()
    {
        // Act
        var result = await _tool.GetTransactionAsync("", CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);

        // Verify cache and API were never called
        _mockCache.Verify(x => x.GetAsync(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);

        _mockStaxApiClient.Verify(x => x.GetAsync<Transaction>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetTransactionAsync_WithWhitespaceId_ReturnsValidationError()
    {
        // Act
        var result = await _tool.GetTransactionAsync("   ", CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var transactionId = "txn_not_found";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws KeyNotFoundException
        _mockStaxApiClient.Setup(x => x.GetAsync<Transaction>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException($"Transaction {transactionId} not found"));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("NOT_FOUND", result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var transactionId = "txn_unauthorized";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws UnauthorizedAccessException
        _mockStaxApiClient.Setup(x => x.GetAsync<Transaction>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("UNAUTHORIZED", result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        var transactionId = "txn_rate_limited";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws rate limit exception
        _mockStaxApiClient.Setup(x => x.GetAsync<Transaction>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("RATE_LIMIT_EXCEEDED", result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenApiReturnsNull_ReturnsNotFoundError()
    {
        // Arrange
        var transactionId = "txn_null_response";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API returns null
        _mockStaxApiClient.Setup(x => x.GetAsync<Transaction?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Transaction?)null);

        // Act
        var result = await _tool.GetTransactionAsync(transactionId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("NOT_FOUND", result);
        Assert.Contains(transactionId, result);
    }

    [Fact]
    public async Task GetTransactionAsync_WhenUnexpectedError_ReturnsInternalError()
    {
        // Arrange
        var transactionId = "txn_error";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws unexpected exception
        _mockStaxApiClient.Setup(x => x.GetAsync<Transaction>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("Database connection failed"));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INTERNAL_ERROR", result);
    }
}
