using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Core.Models;
using StaxMcp.Tools.Invoices;
using Xunit;

namespace StaxMcp.Tests.Unit.Tools;

public class GetInvoiceToolTests
{
    private readonly Mock<IStaxApiClient> _mockStaxApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetInvoiceTool>> _mockLogger;
    private readonly GetInvoiceTool _tool;

    public GetInvoiceToolTests()
    {
        _mockStaxApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetInvoiceTool>>();

        _tool = new GetInvoiceTool(
            _mockStaxApiClient.Object,
            _mockCache.Object,
            _mockLogger.Object);
    }

    [Fact]
    public async Task GetInvoiceAsync_WithValidId_ReturnsInvoiceData()
    {
        // Arrange
        var invoiceId = "inv_test_12345";
        var expectedInvoice = new Invoice
        {
            Id = invoiceId,
            CustomerId = "cust_123",
            Total = 5999,
            Subtotal = 5499,
            Tax = 500,
            Status = "paid",
            Created = DateTime.UtcNow.ToString("o"),
            DueDate = DateTime.UtcNow.AddDays(30).ToString("o"),
            Customer = new InvoiceCustomerInfo
            {
                Id = "cust_123",
                FirstName = "Jane",
                LastName = "Smith",
                Email = "jane.smith@example.com",
                Company = "Acme Corp"
            },
            Items = new List<InvoiceItem>
            {
                new InvoiceItem
                {
                    Id = "item_1",
                    Description = "Professional Services",
                    Quantity = 10,
                    UnitPrice = 549,
                    Total = 5490
                }
            }
        };

        // Mock cache miss (returns null)
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API success
        _mockStaxApiClient.Setup(x => x.GetAsync<Invoice>(
                $"/invoice/{invoiceId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedInvoice);

        // Mock cache set
        _mockCache.Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        Assert.Contains(invoiceId, result);
        Assert.Contains("paid", result);
        Assert.Contains("cust_123", result);

        var invoice = JsonSerializer.Deserialize<Invoice>(result);
        Assert.NotNull(invoice);
        Assert.Equal(invoiceId, invoice.Id);
        Assert.Equal("cust_123", invoice.CustomerId);
        Assert.Equal(5999, invoice.Total);
        Assert.Equal("paid", invoice.Status);
        Assert.NotNull(invoice.Items);
        Assert.Single(invoice.Items);

        // Verify cache was set
        _mockCache.Verify(x => x.SetAsync(
            $"invoice:{invoiceId}",
            It.IsAny<byte[]>(),
            It.IsAny<DistributedCacheEntryOptions>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetInvoiceAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var invoiceId = "inv_cached_12345";
        var cachedInvoice = new Invoice
        {
            Id = invoiceId,
            CustomerId = "cust_456",
            Total = 3999,
            Subtotal = 3500,
            Tax = 499,
            Status = "sent",
            Created = DateTime.UtcNow.ToString("o")
        };
        var cachedJson = JsonSerializer.Serialize(cachedInvoice);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        // Mock cache hit
        _mockCache.Setup(x => x.GetAsync(
                $"invoice:{invoiceId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        Assert.Contains(invoiceId, result);
        Assert.Contains("sent", result);
        Assert.Contains("cust_456", result);

        // Verify API was not called
        _mockStaxApiClient.Verify(x => x.GetAsync<Invoice>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetInvoiceAsync_WithEmptyId_ReturnsValidationError()
    {
        // Act
        var result = await _tool.GetInvoiceAsync("", CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);

        // Verify cache and API were never called
        _mockCache.Verify(x => x.GetAsync(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);

        _mockStaxApiClient.Verify(x => x.GetAsync<Invoice>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetInvoiceAsync_WithWhitespaceId_ReturnsValidationError()
    {
        // Act
        var result = await _tool.GetInvoiceAsync("   ", CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var invoiceId = "inv_not_found";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws KeyNotFoundException
        _mockStaxApiClient.Setup(x => x.GetAsync<Invoice>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException($"Invoice {invoiceId} not found"));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("NOT_FOUND", result);
        Assert.Contains(invoiceId, result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var invoiceId = "inv_unauthorized";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws UnauthorizedAccessException
        _mockStaxApiClient.Setup(x => x.GetAsync<Invoice>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("UNAUTHORIZED", result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        var invoiceId = "inv_rate_limited";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws rate limit exception
        _mockStaxApiClient.Setup(x => x.GetAsync<Invoice>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("RATE_LIMIT_EXCEEDED", result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenApiReturnsNull_ReturnsNotFoundError()
    {
        // Arrange
        var invoiceId = "inv_null_response";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API returns null
        _mockStaxApiClient.Setup(x => x.GetAsync<Invoice?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Invoice?)null);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("NOT_FOUND", result);
        Assert.Contains(invoiceId, result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenUnexpectedError_ReturnsInternalError()
    {
        // Arrange
        var invoiceId = "inv_error";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws unexpected exception
        _mockStaxApiClient.Setup(x => x.GetAsync<Invoice>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("Database connection failed"));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INTERNAL_ERROR", result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WithDraftStatus_ReturnsCorrectStatus()
    {
        // Arrange
        var invoiceId = "inv_draft";
        var invoice = new Invoice
        {
            Id = invoiceId,
            CustomerId = "cust_789",
            Total = 1000,
            Subtotal = 900,
            Tax = 100,
            Status = "draft",
            Created = DateTime.UtcNow.ToString("o")
        };

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<Invoice>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        _mockCache.Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        Assert.Contains("draft", result);
        Assert.Contains(invoiceId, result);
    }

    [Fact]
    public async Task GetInvoiceAsync_WithMultipleItems_ReturnsAllItems()
    {
        // Arrange
        var invoiceId = "inv_multi_items";
        var invoice = new Invoice
        {
            Id = invoiceId,
            CustomerId = "cust_multi",
            Total = 10000,
            Subtotal = 9000,
            Tax = 1000,
            Status = "paid",
            Created = DateTime.UtcNow.ToString("o"),
            Items = new List<InvoiceItem>
            {
                new InvoiceItem
                {
                    Id = "item_1",
                    Description = "Service A",
                    Quantity = 5,
                    UnitPrice = 1000,
                    Total = 5000
                },
                new InvoiceItem
                {
                    Id = "item_2",
                    Description = "Service B",
                    Quantity = 2,
                    UnitPrice = 2000,
                    Total = 4000
                }
            }
        };

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<Invoice>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        _mockCache.Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId, CancellationToken.None);

        // Assert
        var deserializedInvoice = JsonSerializer.Deserialize<Invoice>(result);
        Assert.NotNull(deserializedInvoice);
        Assert.NotNull(deserializedInvoice.Items);
        Assert.Equal(2, deserializedInvoice.Items.Count);
        Assert.Contains(deserializedInvoice.Items, item => item.Description == "Service A");
        Assert.Contains(deserializedInvoice.Items, item => item.Description == "Service B");
    }
}
