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
    private readonly Mock<IStaxApiClient> _mockStaxApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<ListPaymentMethodsTool>> _mockLogger;
    private readonly ListPaymentMethodsTool _tool;

    public ListPaymentMethodsToolTests()
    {
        _mockStaxApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<ListPaymentMethodsTool>>();
        _tool = new ListPaymentMethodsTool(
            _mockStaxApiClient.Object,
            _mockCache.Object,
            _mockLogger.Object);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithDefaultParameters_ReturnsSuccessfully()
    {
        // Arrange
        var mockResponse = CreateMockPaymentMethodListResponse(3, 1, 20, 50);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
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
        result.Should().NotBeNullOrEmpty();

        var response = JsonSerializer.Deserialize<PaymentMethodListResponse>(result);
        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(3);
        response.Pagination.Should().NotBeNull();
        response.Pagination!.CurrentPage.Should().Be(1);
        response.Pagination.PerPage.Should().Be(20);
        response.Pagination.Total.Should().Be(50);

        _mockStaxApiClient.Verify(x => x.GetAsync<PaymentMethodListResponse>(
            "/payment-methods",
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithCustomPagination_UsesCorrectParameters()
    {
        // Arrange
        var mockResponse = CreateMockPaymentMethodListResponse(50, 2, 50, 100);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                "/payment-methods",
                It.Is<IDictionary<string, string>>(d =>
                    d["page"] == "2" &&
                    d["per_page"] == "50"),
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
        var result = await _tool.ListPaymentMethodsAsync(page: 2, pageSize: 50);

        // Assert
        result.Should().NotBeNullOrEmpty();

        var response = JsonSerializer.Deserialize<PaymentMethodListResponse>(result);
        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(50);
        response.Pagination!.CurrentPage.Should().Be(2);
        response.Pagination.PerPage.Should().Be(50);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithCustomerFilter_IncludesCustomerIdInQuery()
    {
        // Arrange
        var customerId = "cust_test123";
        var mockResponse = CreateMockPaymentMethodListResponse(2, 1, 20, 2);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                "/payment-methods",
                It.Is<IDictionary<string, string>>(d =>
                    d.ContainsKey("customer_id") &&
                    d["customer_id"] == customerId),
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
        var result = await _tool.ListPaymentMethodsAsync(customerId: customerId);

        // Assert
        result.Should().NotBeNullOrEmpty();
        _mockStaxApiClient.Verify(x => x.GetAsync<PaymentMethodListResponse>(
            "/payment-methods",
            It.Is<IDictionary<string, string>>(d => d["customer_id"] == customerId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithMethodFilter_IncludesMethodInQuery()
    {
        // Arrange
        var method = "card";
        var mockResponse = CreateMockPaymentMethodListResponse(5, 1, 20, 10);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                "/payment-methods",
                It.Is<IDictionary<string, string>>(d =>
                    d.ContainsKey("method") &&
                    d["method"] == method),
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
        var result = await _tool.ListPaymentMethodsAsync(method: method);

        // Assert
        result.Should().NotBeNullOrEmpty();
        _mockStaxApiClient.Verify(x => x.GetAsync<PaymentMethodListResponse>(
            "/payment-methods",
            It.Is<IDictionary<string, string>>(d => d["method"] == method),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithIsDefaultFilter_IncludesIsDefaultInQuery()
    {
        // Arrange
        var mockResponse = CreateMockPaymentMethodListResponse(1, 1, 20, 1);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                "/payment-methods",
                It.Is<IDictionary<string, string>>(d =>
                    d.ContainsKey("is_default") &&
                    d["is_default"] == "true"),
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
        var result = await _tool.ListPaymentMethodsAsync(isDefault: true);

        // Assert
        result.Should().NotBeNullOrEmpty();
        _mockStaxApiClient.Verify(x => x.GetAsync<PaymentMethodListResponse>(
            "/payment-methods",
            It.Is<IDictionary<string, string>>(d => d["is_default"] == "true"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithCachedData_ReturnsCachedResponse()
    {
        // Arrange
        var mockResponse = CreateMockPaymentMethodListResponse(3, 1, 20, 50);
        var cachedJson = JsonSerializer.Serialize(mockResponse);
        var cachedBytes = System.Text.Encoding.UTF8.GetBytes(cachedJson);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        result.Should().NotBeNullOrEmpty();

        var response = JsonSerializer.Deserialize<PaymentMethodListResponse>(result);
        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(3);

        // Verify API was NOT called
        _mockStaxApiClient.Verify(x => x.GetAsync<PaymentMethodListResponse>(
            It.IsAny<string>(),
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithNegativePageNumber_ReturnsInvalidInputError()
    {
        // Act
        var result = await _tool.ListPaymentMethodsAsync(page: -1);

        // Assert
        result.Should().Contain("INVALID_INPUT");
        result.Should().Contain("Page number must be at least 1");

        _mockStaxApiClient.Verify(x => x.GetAsync<PaymentMethodListResponse>(
            It.IsAny<string>(),
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithInvalidMethod_ReturnsInvalidInputError()
    {
        // Act
        var result = await _tool.ListPaymentMethodsAsync(method: "invalid_method");

        // Assert
        result.Should().Contain("INVALID_INPUT");
        result.Should().Contain("Invalid method type");

        _mockStaxApiClient.Verify(x => x.GetAsync<PaymentMethodListResponse>(
            It.IsAny<string>(),
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WhenUnauthorized_ReturnsUnauthorizedError()
    {
        // Arrange
        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        result.Should().Contain("UNAUTHORIZED");
        result.Should().Contain("Authentication failed");
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WhenRateLimitExceeded_ReturnsRateLimitError()
    {
        // Arrange
        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<PaymentMethodListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        result.Should().Contain("RATE_LIMIT_EXCEEDED");
        result.Should().Contain("Rate limit exceeded");
    }

    private static PaymentMethodListResponse CreateMockPaymentMethodListResponse(
        int itemCount,
        int currentPage,
        int perPage,
        int total)
    {
        var paymentMethods = new List<PaymentMethod>();
        for (int i = 0; i < itemCount; i++)
        {
            paymentMethods.Add(new PaymentMethod
            {
                Id = $"pm_test{i + 1}",
                CustomerId = "cust_test123",
                Method = i % 2 == 0 ? "card" : "bank_account",
                PersonName = $"Test User {i + 1}",
                CardType = i % 2 == 0 ? "visa" : null,
                LastFour = i % 2 == 0 ? "4242" : null,
                BankName = i % 2 == 1 ? "Test Bank" : null,
                BankType = i % 2 == 1 ? "checking" : null,
                IsDefault = i == 0,
                Created = DateTime.UtcNow.AddDays(-30 + i).ToString("O"),
                Updated = DateTime.UtcNow.AddDays(-5 + i).ToString("O")
            });
        }

        var totalPages = (int)Math.Ceiling((double)total / perPage);

        return new PaymentMethodListResponse
        {
            Data = paymentMethods,
            Pagination = new PaginationInfo
            {
                Total = total,
                PerPage = perPage,
                CurrentPage = currentPage,
                TotalPages = totalPages,
                HasNext = currentPage < totalPages,
                HasPrevious = currentPage > 1
            }
        };
    }
}
