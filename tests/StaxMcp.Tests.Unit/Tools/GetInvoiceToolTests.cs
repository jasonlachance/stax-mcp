using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Invoices;
using System.Text;
using System.Text.Json;
using Xunit;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class GetInvoiceToolTests
{
    private readonly Mock<IStaxApiClient> _mockApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetInvoiceTool>> _mockLogger;
    private readonly GetInvoiceTool _tool;

    public GetInvoiceToolTests()
    {
        _mockApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetInvoiceTool>>();
        _tool = new GetInvoiceTool(_mockApiClient.Object, _mockCache.Object, _mockLogger.Object);
    }

    #region Happy Path Tests

    [Fact]
    public async Task GetInvoiceAsync_WithValidId_ReturnsInvoice()
    {
        // Arrange
        var invoiceId = "inv_test123";
        var invoice = CreateSampleInvoice(invoiceId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Invoice?>(
                $"/invoice/{invoiceId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        Assert.NotNull(result);
        var deserializedResult = JsonSerializer.Deserialize<Invoice>(result);
        Assert.NotNull(deserializedResult);
        Assert.Equal(invoiceId, deserializedResult.Id);
        Assert.Equal("paid", deserializedResult.Status);
    }

    [Fact]
    public async Task GetInvoiceAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var invoiceId = "inv_cached123";
        var invoice = CreateSampleInvoice(invoiceId);
        var cachedJson = JsonSerializer.Serialize(invoice);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        Assert.NotNull(result);
        Assert.Contains(invoiceId, result);

        // Verify API was NOT called
        _mockApiClient.Verify(x => x.GetAsync<Invoice?>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetInvoiceAsync_AfterFetching_CachesResult()
    {
        // Arrange
        var invoiceId = "inv_cache_test";
        var invoice = CreateSampleInvoice(invoiceId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Invoice?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        // Act
        await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        _mockCache.Verify(x => x.SetAsync(
            It.IsAny<string>(),
            It.IsAny<byte[]>(),
            It.IsAny<DistributedCacheEntryOptions>(),
            default), Times.Once);
    }

    #endregion

    #region Validation Tests

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetInvoiceAsync_WithInvalidId_ReturnsError(string? invoiceId)
    {
        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId!);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);
    }

    #endregion

    #region Error Handling Tests

    [Fact]
    public async Task GetInvoiceAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var invoiceId = "inv_notfound";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Invoice?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Invoice?)null);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        Assert.Contains("NOT_FOUND", result);
        Assert.Contains(invoiceId, result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var invoiceId = "inv_auth_fail";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Invoice?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        Assert.Contains("UNAUTHORIZED", result);
        Assert.Contains("Authentication failed", result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        var invoiceId = "inv_rate_limit";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Invoice?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        Assert.Contains("RATE_LIMIT_EXCEEDED", result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenApiThrowsException_ReturnsInternalError()
    {
        // Arrange
        var invoiceId = "inv_error";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Invoice?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Network error"));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        Assert.Contains("INTERNAL_ERROR", result);
        Assert.Contains("Network error", result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenCacheThrows_StillFetchesFromApi()
    {
        // Arrange
        var invoiceId = "inv_cache_fail";
        var invoice = CreateSampleInvoice(invoiceId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ThrowsAsync(new InvalidOperationException("Cache unavailable"));

        _mockApiClient.Setup(x => x.GetAsync<Invoice?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        Assert.NotNull(result);
        Assert.Contains(invoiceId, result);
    }

    #endregion

    #region Helper Methods

    private static Invoice CreateSampleInvoice(string id)
    {
        return new Invoice
        {
            Id = id,
            CustomerId = "cus_123",
            Total = 10000,
            Subtotal = 8500,
            Tax = 1500,
            Status = "paid",
            DueDate = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd"),
            Created = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
        };
    }

    #endregion
}
