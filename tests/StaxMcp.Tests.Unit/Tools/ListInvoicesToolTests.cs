using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Invoices;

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
        _tool = new ListInvoicesTool(
            _mockApiClient.Object,
            _mockCache.Object,
            _mockLogger.Object);
    }

    #region Happy Path Tests

    [Fact]
    public async Task ListInvoicesAsync_WithDefaultParameters_ReturnsSuccessfully()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(3, 1, 20, 50);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>(
                "/invoices",
                It.Is<IDictionary<string, string>>(d =>
                    d["page"] == "1" &&
                    d["per_page"] == "20"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResponse);

        _mockCache
            .Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        result.Should().NotBeNull();

        using var doc = JsonDocument.Parse(result);
        var root = doc.RootElement;

        root.TryGetProperty("success", out var success).Should().BeTrue();
        success.GetBoolean().Should().BeTrue();

        root.TryGetProperty("data", out var data).Should().BeTrue();
        var response = JsonSerializer.Deserialize<InvoiceListResponse>(data.GetRawText());

        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(3);
        response.Pagination.Should().NotBeNull();
        response.Pagination!.CurrentPage.Should().Be(1);
        response.Pagination.PerPage.Should().Be(20);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithCustomPagination_UsesCorrectParameters()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(5, 3, 25, 100);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>(
                "/invoices",
                It.Is<IDictionary<string, string>>(d =>
                    d["page"] == "3" &&
                    d["per_page"] == "25"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResponse);

        _mockCache
            .Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.ListInvoicesAsync(page: 3, pageSize: 25);

        // Assert
        result.Should().NotBeNull();

        using var doc = JsonDocument.Parse(result);
        var root = doc.RootElement;

        root.TryGetProperty("success", out var success).Should().BeTrue();
        success.GetBoolean().Should().BeTrue();

        root.TryGetProperty("data", out var data).Should().BeTrue();
        var response = JsonSerializer.Deserialize<InvoiceListResponse>(data.GetRawText());

        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(5);
        response.Pagination.Should().NotBeNull();
        response.Pagination!.CurrentPage.Should().Be(3);
        response.Pagination.PerPage.Should().Be(25);
    }

    #endregion

    #region Cache Behavior Tests

    [Fact]
    public async Task ListInvoicesAsync_WithCachedData_ReturnsCachedResponse()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(2, 1, 20, 50);
        var wrappedResponse = new { success = true, data = mockResponse };
        var cachedJson = JsonSerializer.Serialize(wrappedResponse);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        result.Should().NotBeNull();

        using var doc = JsonDocument.Parse(result);
        var root = doc.RootElement;
        root.TryGetProperty("data", out var data).Should().BeTrue();
        var response = JsonSerializer.Deserialize<InvoiceListResponse>(data.GetRawText());
        response!.Data.Should().HaveCount(2);

        _mockApiClient.Verify(
            x => x.GetAsync<InvoiceListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()),
            Times.Never,
            "Should not call API when cached data exists");
    }

    [Fact]
    public async Task ListInvoicesAsync_OnSuccess_CachesResponse()
    {
        // Arrange
        var mockResponse = CreateMockInvoiceListResponse(4, 1, 20, 80);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<InvoiceListResponse>(
                "/invoices",
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(mockResponse);

        _mockCache
            .Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        await _tool.ListInvoicesAsync();

        // Assert
        _mockCache.Verify(
            x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.Is<DistributedCacheEntryOptions>(opts =>
                    opts.AbsoluteExpirationRelativeToNow == TimeSpan.FromMinutes(5)),
                It.IsAny<CancellationToken>()),
            Times.Once,
            "Should cache successful response with 5 minute TTL");
    }

    #endregion

    #region Helper Methods

    private InvoiceListResponse CreateMockInvoiceListResponse(int count, int page, int perPage, int total)
    {
        var invoices = new List<Invoice>();
        for (int i = 1; i <= count; i++)
        {
            invoices.Add(TestDataBuilder.CreateSampleInvoice(
                id: $"inv_{i:D3}",
                customerId: $"cus_{i:D3}",
                total: i * 100,
                status: "paid"));
        }

        return new InvoiceListResponse
        {
            Data = invoices,
            Pagination = new PaginationInfo
            {
                CurrentPage = page,
                PerPage = perPage,
                Total = total,
                TotalPages = (int)Math.Ceiling((double)total / perPage),
                HasNext = (page * perPage) < total,
                HasPrevious = page > 1
            }
        };
    }

    #endregion
}
