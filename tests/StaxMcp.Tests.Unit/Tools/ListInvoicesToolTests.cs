using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Invoices;
using Xunit;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class ListInvoicesToolTests
{
    private readonly Mock<IStaxApiClient> _mockApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<ListInvoicesTool>> _mockLogger;
    private readonly ListInvoicesTool _tool;

    public ListInvoicesToolTests()
    {
        _mockApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<ListInvoicesTool>>();
        _tool = new ListInvoicesTool(_mockApiClient.Object, _mockCache.Object, _mockLogger.Object);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithDefaultParameters_ReturnsSuccessfully()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(3, 1, 20, 50);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>("/invoices", It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResponse);

        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        Assert.NotNull(result);
        var jsonDoc = JsonDocument.Parse(result);
        Assert.True(jsonDoc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(3, jsonDoc.RootElement.GetProperty("data").GetProperty("data").GetArrayLength());

        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>("/invoices",
                It.Is<Dictionary<string, string>>(d => d["page"] == "1" && d["per_page"] == "20"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }    [Fact]
    public async Task ListInvoicesAsync_WithCustomPagination_UsesCorrectParameters()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(50, 2, 50, 100);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>("/invoices", It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResponse);

        // Act
        var result = await _tool.ListInvoicesAsync(page: 2, pageSize: 50);

        // Assert
        Assert.NotNull(result);
        var jsonDoc = JsonDocument.Parse(result);
        Assert.True(jsonDoc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(2, jsonDoc.RootElement.GetProperty("data").GetProperty("pagination").GetProperty("current_page").GetInt32());
        Assert.Equal(2, jsonDoc.RootElement.GetProperty("data").GetProperty("pagination").GetProperty("total_pages").GetInt32());

        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>("/invoices",
                It.Is<Dictionary<string, string>>(d => d["page"] == "2" && d["per_page"] == "50"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithCustomerFilter_IncludesCustomerIdInQuery()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(5, 1, 20, 5);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>("/invoices", It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResponse);

        // Act
        var result = await _tool.ListInvoicesAsync(customerId: "cust_test123");

        // Assert
        Assert.NotNull(result);
        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>("/invoices",
                It.Is<Dictionary<string, string>>(d => d.ContainsKey("customer_id") && d["customer_id"] == "cust_test123"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithStatusFilter_IncludesStatusInQuery()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(3, 1, 20, 3);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>("/invoices", It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResponse);

        // Act
        var result = await _tool.ListInvoicesAsync(status: "paid");

        // Assert
        Assert.NotNull(result);
        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>("/invoices",
                It.Is<Dictionary<string, string>>(d => d.ContainsKey("status") && d["status"] == "paid"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithDateRangeFilter_IncludesDatesInQuery()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(10, 1, 20, 10);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>("/invoices", It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResponse);

        var startDate = "2024-01-01T00:00:00Z";
        var endDate = "2024-12-31T23:59:59Z";

        // Act
        var result = await _tool.ListInvoicesAsync(startDate: startDate, endDate: endDate);

        // Assert
        Assert.NotNull(result);
        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>("/invoices",
                It.Is<Dictionary<string, string>>(d =>
                    d.ContainsKey("start_date") && d["start_date"] == startDate &&
                    d.ContainsKey("end_date") && d["end_date"] == endDate),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithCachedData_ReturnsCachedResponse()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(2, 1, 20, 2);
        var cachedJson = JsonSerializer.Serialize(new { success = true, data = mockResponse });
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        Assert.NotNull(result);
        Assert.Equal(cachedJson, result);
        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithNegativePageNumber_ReturnsInvalidInputError()
    {
        // Act
        var result = await _tool.ListInvoicesAsync(page: -1);

        // Assert
        Assert.NotNull(result);
        var jsonDoc = JsonDocument.Parse(result);
        Assert.False(jsonDoc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("INVALID_INPUT", jsonDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("Page number must be at least 1", jsonDoc.RootElement.GetProperty("error").GetProperty("message").GetString());

        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithInvalidStatus_ReturnsInvalidInputError()
    {
        // Act
        var result = await _tool.ListInvoicesAsync(status: "invalid_status");

        // Assert
        Assert.NotNull(result);
        var jsonDoc = JsonDocument.Parse(result);
        Assert.False(jsonDoc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("INVALID_INPUT", jsonDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("Invalid status", jsonDoc.RootElement.GetProperty("error").GetProperty("message").GetString());

        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithInvalidStartDate_ReturnsInvalidInputError()
    {
        // Act
        var result = await _tool.ListInvoicesAsync(startDate: "not-a-date");

        // Assert
        Assert.NotNull(result);
        var jsonDoc = JsonDocument.Parse(result);
        Assert.False(jsonDoc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("INVALID_INPUT", jsonDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("Invalid startDate format", jsonDoc.RootElement.GetProperty("error").GetProperty("message").GetString());

        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithInvalidSortBy_ReturnsInvalidInputError()
    {
        // Act
        var result = await _tool.ListInvoicesAsync(sortBy: "invalid_field");

        // Assert
        Assert.NotNull(result);
        var jsonDoc = JsonDocument.Parse(result);
        Assert.False(jsonDoc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("INVALID_INPUT", jsonDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("Invalid sortBy field", jsonDoc.RootElement.GetProperty("error").GetProperty("message").GetString());

        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ListInvoicesAsync_WhenUnauthorized_ReturnsUnauthorizedError()
    {
        // Arrange
        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>("/invoices", It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        Assert.NotNull(result);
        var jsonDoc = JsonDocument.Parse(result);
        Assert.False(jsonDoc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("UNAUTHORIZED", jsonDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task ListInvoicesAsync_WhenRateLimitExceeded_ReturnsRateLimitError()
    {
        // Arrange
        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>("/invoices", It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        Assert.NotNull(result);
        var jsonDoc = JsonDocument.Parse(result);
        Assert.False(jsonDoc.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("RATE_LIMIT_EXCEEDED", jsonDoc.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    private static InvoiceListResponse CreateMockInvoiceListResponse(int count, int page, int pageSize, int total)
    {
        var invoices = new List<Invoice>();
        for (int i = 0; i < count; i++)
        {
            invoices.Add(new Invoice
            {
                Id = $"inv_{i + 1}",
                CustomerId = $"cust_{(i % 3) + 1}",
                Total = (i + 1) * 10000, // Amount in cents
                Subtotal = (i + 1) * 9000,
                Tax = (i + 1) * 1000,
                Status = i % 2 == 0 ? "paid" : "sent",
                Created = DateTime.UtcNow.AddDays(-30 + i).ToString("O"),
                DueDate = DateTime.UtcNow.AddDays(30 - i).ToString("O"),
                Customer = new InvoiceCustomerInfo
                {
                    Id = $"cust_{(i % 3) + 1}",
                    FirstName = "Test",
                    LastName = $"Customer{i + 1}",
                    Email = $"customer{i + 1}@example.com"
                }
            });
        }

        return new InvoiceListResponse
        {
            Data = invoices,
            Pagination = new PaginationInfo
            {
                Total = total,
                PerPage = pageSize,
                CurrentPage = page,
                TotalPages = (int)Math.Ceiling((double)total / pageSize),
                HasNext = page * pageSize < total,
                HasPrevious = page > 1
            }
        };
    }
}
