using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.PaymentMethods;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class ListPaymentMethodsToolTests
{
    private readonly Mock<IStaxApiClient> _mockApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<ListPaymentMethodsTool>> _mockLogger;
    private readonly ListPaymentMethodsTool _tool;

    public ListPaymentMethodsToolTests()
    {
        _mockApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<ListPaymentMethodsTool>>();
        _tool = new ListPaymentMethodsTool(
            _mockApiClient.Object,
            _mockCache.Object,
            _mockLogger.Object);
    }

    #region Happy Path Tests

    [Fact]
    public async Task ListPaymentMethodsAsync_WithDefaultParameters_ReturnsSuccessfully()
    {
        // Arrange
        var mockResponse = CreateMockPaymentMethodListResponse(3, 1, 20, 50);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                "/payment-methods",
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
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        result.Should().NotBeNull();
        var response = JsonSerializer.Deserialize<PaymentMethodListResponse>(result);
        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(3);
        response.Pagination.Should().NotBeNull();
        response.Pagination!.CurrentPage.Should().Be(1);
        response.Pagination.PerPage.Should().Be(20);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithCustomPagination_UsesCorrectParameters()
    {
        // Arrange
        var mockResponse = CreateMockPaymentMethodListResponse(5, 3, 25, 100);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                "/payment-methods",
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
        var result = await _tool.ListPaymentMethodsAsync(page: 3, pageSize: 25);

        // Assert
        result.Should().NotBeNull();
        var response = JsonSerializer.Deserialize<PaymentMethodListResponse>(result);
        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(5);
        response.Pagination.Should().NotBeNull();
        response.Pagination!.CurrentPage.Should().Be(3);
        response.Pagination.PerPage.Should().Be(25);
    }

    #endregion

    #region Cache Behavior Tests

    [Fact]
    public async Task ListPaymentMethodsAsync_WithCachedData_ReturnsCachedResponse()
    {
        // Arrange
        var mockResponse = CreateMockPaymentMethodListResponse(2, 1, 20, 50);
        var cachedJson = JsonSerializer.Serialize(mockResponse);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        result.Should().NotBeNull();
        var response = JsonSerializer.Deserialize<PaymentMethodListResponse>(result);
        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(2);

        _mockApiClient.Verify(
            x => x.GetAsync<PaymentMethodListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()),
            Times.Never,
            "Should not call API when cached data exists");
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_OnSuccess_CachesResponse()
    {
        // Arrange
        var mockResponse = CreateMockPaymentMethodListResponse(4, 1, 20, 80);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                "/payment-methods",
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
        await _tool.ListPaymentMethodsAsync();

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

    private PaymentMethodListResponse CreateMockPaymentMethodListResponse(int count, int page, int perPage, int total)
    {
        var paymentMethods = new List<PaymentMethod>();
        for (int i = 1; i <= count; i++)
        {
            paymentMethods.Add(TestDataBuilder.CreateSamplePaymentMethod(
                id: $"pm_{i:D3}",
                customerId: $"cus_{i:D3}",
                method: "card",
                lastFour: $"{1000 + i}"));
        }

        return new PaymentMethodListResponse
        {
            Data = paymentMethods,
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
