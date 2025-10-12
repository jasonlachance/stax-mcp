using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Transactions;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class ListTransactionsToolTests
{
    private readonly Mock<IStaxApiClient> _mockStaxApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<ListTransactionsTool>> _mockLogger;
    private readonly ListTransactionsTool _tool;

    public ListTransactionsToolTests()
    {
        _mockStaxApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<ListTransactionsTool>>();
        _tool = new ListTransactionsTool(
            _mockStaxApiClient.Object,
            _mockCache.Object,
            _mockLogger.Object);
    }

    [Fact]
    public async Task ListTransactionsAsync_WithDefaultParameters_ReturnsSuccessfully()
    {
        // Arrange
        var mockResponse = CreateMockTransactionListResponse(5, 1, 20, 100);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                "/transactions",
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
        var result = await _tool.ListTransactionsAsync();

        // Assert
        result.Should().NotBeNullOrEmpty();

        var response = JsonSerializer.Deserialize<TransactionListResponse>(result);
        response.Should().NotBeNull();
        response!.Data.Should().HaveCount(5);
        response.Pagination.Should().NotBeNull();
        response.Pagination!.CurrentPage.Should().Be(1);
        response.Pagination.PerPage.Should().Be(20);
        response.Pagination.Total.Should().Be(100);

        _mockStaxApiClient.Verify(x => x.GetAsync<TransactionListResponse>(
            "/transactions",
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListTransactionsAsync_WithCustomPagination_UsesCorrectParameters()
    {
        // Arrange
        var mockResponse = CreateMockTransactionListResponse(50, 2, 50, 100);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                "/transactions",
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
        var result = await _tool.ListTransactionsAsync(page: 2, pageSize: 50);

        // Assert
        var response = JsonSerializer.Deserialize<TransactionListResponse>(result);
        response!.Pagination!.CurrentPage.Should().Be(2);
        response.Pagination.PerPage.Should().Be(50);
    }

    [Fact]
    public async Task ListTransactionsAsync_WithFilters_AppliesFiltersCorrectly()
    {
        // Arrange
        var mockResponse = CreateMockTransactionListResponse(3, 1, 20, 3);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                "/transactions",
                It.Is<IDictionary<string, string>>(d =>
                    d.ContainsKey("customer_id") && d["customer_id"] == "cust_123" &&
                    d.ContainsKey("status") && d["status"] == "approved" &&
                    d.ContainsKey("start_date") && d["start_date"] == "2024-01-01" &&
                    d.ContainsKey("end_date") && d["end_date"] == "2024-12-31"),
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
        var result = await _tool.ListTransactionsAsync(
            customerId: "cust_123",
            status: "approved",
            startDate: "2024-01-01",
            endDate: "2024-12-31");

        // Assert
        result.Should().NotBeNullOrEmpty();

        _mockStaxApiClient.Verify(x => x.GetAsync<TransactionListResponse>(
            "/transactions",
            It.Is<IDictionary<string, string>>(d =>
                d["customer_id"] == "cust_123" &&
                d["status"] == "approved"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListTransactionsAsync_WithSorting_AppliesSortingCorrectly()
    {
        // Arrange
        var mockResponse = CreateMockTransactionListResponse(10, 1, 20, 100);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                "/transactions",
                It.Is<IDictionary<string, string>>(d =>
                    d.ContainsKey("sort_by") && d["sort_by"] == "total" &&
                    d.ContainsKey("sort_order") && d["sort_order"] == "asc"),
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
        var result = await _tool.ListTransactionsAsync(
            sortBy: "total",
            sortOrder: "asc");

        // Assert
        _mockStaxApiClient.Verify(x => x.GetAsync<TransactionListResponse>(
            "/transactions",
            It.Is<IDictionary<string, string>>(d =>
                d["sort_by"] == "total" &&
                d["sort_order"] == "asc"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(0, "Page number must be at least 1")]
    [InlineData(-1, "Page number must be at least 1")]
    public async Task ListTransactionsAsync_WithInvalidPageNumber_ReturnsError(int page, string expectedError)
    {
        // Act
        var result = await _tool.ListTransactionsAsync(page: page);

        // Assert
        result.Should().Contain(expectedError);
        result.Should().Contain("INVALID_INPUT");

        _mockStaxApiClient.Verify(
            x => x.GetAsync<TransactionListResponse>(It.IsAny<string>(), It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(0, "Page size must be at least 1")]
    [InlineData(-5, "Page size must be at least 1")]
    public async Task ListTransactionsAsync_WithInvalidPageSize_ReturnsError(int pageSize, string expectedError)
    {
        // Act
        var result = await _tool.ListTransactionsAsync(pageSize: pageSize);

        // Assert
        result.Should().Contain(expectedError);
        result.Should().Contain("INVALID_INPUT");
    }

    [Theory]
    [InlineData(101)]
    [InlineData(200)]
    public async Task ListTransactionsAsync_WithPageSizeOver100_AcceptsButClampsTo100(int pageSize)
    {
        // Arrange
        var mockResponse = CreateMockTransactionListResponse(100, 1, 100, 500);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                "/transactions",
                It.Is<IDictionary<string, string>>(d => d["per_page"] == "100"),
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
        var result = await _tool.ListTransactionsAsync(pageSize: pageSize);

        // Assert - should clamp to 100
        result.Should().NotContain("INVALID_INPUT");

        _mockStaxApiClient.Verify(x => x.GetAsync<TransactionListResponse>(
            "/transactions",
            It.Is<IDictionary<string, string>>(d => d["per_page"] == "100"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("invalid-date", "Invalid start date format")]
    [InlineData("2024/01/01", "Invalid start date format")]
    [InlineData("01-01-2024", "Invalid start date format")]
    public async Task ListTransactionsAsync_WithInvalidStartDate_ReturnsError(string startDate, string expectedError)
    {
        // Act
        var result = await _tool.ListTransactionsAsync(startDate: startDate);

        // Assert
        result.Should().Contain(expectedError);
        result.Should().Contain("INVALID_INPUT");
    }

    [Theory]
    [InlineData("invalid-date", "Invalid end date format")]
    public async Task ListTransactionsAsync_WithInvalidEndDate_ReturnsError(string endDate, string expectedError)
    {
        // Act
        var result = await _tool.ListTransactionsAsync(endDate: endDate);

        // Assert
        result.Should().Contain(expectedError);
        result.Should().Contain("INVALID_INPUT");
    }

    [Fact]
    public async Task ListTransactionsAsync_WithStartDateAfterEndDate_ReturnsError()
    {
        // Act
        var result = await _tool.ListTransactionsAsync(
            startDate: "2024-12-31",
            endDate: "2024-01-01");

        // Assert
        result.Should().Contain("Start date cannot be after end date");
        result.Should().Contain("INVALID_INPUT");
    }

    [Theory]
    [InlineData("invalid_status")]
    [InlineData("completed")]
    [InlineData("success")]
    public async Task ListTransactionsAsync_WithInvalidStatus_ReturnsError(string status)
    {
        // Act
        var result = await _tool.ListTransactionsAsync(status: status);

        // Assert
        result.Should().Contain("Invalid status");
        result.Should().Contain("INVALID_INPUT");
    }

    [Theory]
    [InlineData("approved")]
    [InlineData("declined")]
    [InlineData("pending")]
    [InlineData("failed")]
    [InlineData("voided")]
    [InlineData("refunded")]
    public async Task ListTransactionsAsync_WithValidStatus_AcceptsStatus(string status)
    {
        // Arrange
        var mockResponse = CreateMockTransactionListResponse(1, 1, 20, 1);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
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
        var result = await _tool.ListTransactionsAsync(status: status);

        // Assert
        result.Should().NotContain("INVALID_INPUT");
    }

    [Theory]
    [InlineData("invalid_field")]
    [InlineData("amount")]
    [InlineData("date")]
    public async Task ListTransactionsAsync_WithInvalidSortBy_ReturnsError(string sortBy)
    {
        // Act
        var result = await _tool.ListTransactionsAsync(sortBy: sortBy);

        // Assert
        result.Should().Contain("Invalid sort field");
        result.Should().Contain("INVALID_INPUT");
    }

    [Theory]
    [InlineData("ascending")]
    [InlineData("descending")]
    [InlineData("up")]
    public async Task ListTransactionsAsync_WithInvalidSortOrder_ReturnsError(string sortOrder)
    {
        // Act
        var result = await _tool.ListTransactionsAsync(sortOrder: sortOrder);

        // Assert
        result.Should().Contain("Invalid sort order");
        result.Should().Contain("INVALID_INPUT");
    }

    [Fact]
    public async Task ListTransactionsAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var mockResponse = CreateMockTransactionListResponse(3, 1, 20, 3);
        var cachedJson = JsonSerializer.Serialize(mockResponse);
        var cachedBytes = System.Text.Encoding.UTF8.GetBytes(cachedJson);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.ListTransactionsAsync();

        // Assert
        result.Should().Be(cachedJson);

        // Verify API was NOT called
        _mockStaxApiClient.Verify(
            x => x.GetAsync<TransactionListResponse>(It.IsAny<string>(), It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ListTransactionsAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.ListTransactionsAsync();

        // Assert
        result.Should().Contain("UNAUTHORIZED");
        result.Should().Contain("Authentication failed");
    }

    [Fact]
    public async Task ListTransactionsAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.ListTransactionsAsync();

        // Assert
        result.Should().Contain("RATE_LIMIT_EXCEEDED");
        result.Should().Contain("Rate limit exceeded");
    }

    [Fact]
    public async Task ListTransactionsAsync_WhenApiThrowsException_ReturnsInternalError()
    {
        // Arrange
        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient
            .Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("Network error"));

        // Act
        var result = await _tool.ListTransactionsAsync();

        // Assert
        result.Should().Contain("INTERNAL_ERROR");
        result.Should().Contain("An error occurred while retrieving transactions");
    }

    private static TransactionListResponse CreateMockTransactionListResponse(
        int count,
        int currentPage,
        int perPage,
        int total)
    {
        var transactions = new List<Transaction>();

        for (int i = 0; i < count; i++)
        {
            transactions.Add(new Transaction
            {
                Id = $"txn_{Guid.NewGuid():N}",
                Total = (i + 1) * 1000,
                Status = i % 2 == 0 ? "approved" : "pending",
                Created = DateTime.UtcNow.AddDays(-i).ToString("O"),
                Customer = new CustomerInfo
                {
                    Id = $"cust_{i}",
                    FirstName = $"Customer",
                    LastName = $"{i}",
                    Email = $"customer{i}@example.com"
                },
                PaymentMethod = new TransactionPaymentMethod
                {
                    Type = "card",
                    CardType = "visa",
                    LastFour = "4242"
                }
            });
        }

        return new TransactionListResponse
        {
            Data = transactions,
            Pagination = new PaginationInfo
            {
                Total = total,
                PerPage = perPage,
                CurrentPage = currentPage,
                TotalPages = (int)Math.Ceiling((double)total / perPage),
                HasNext = currentPage < (int)Math.Ceiling((double)total / perPage),
                HasPrevious = currentPage > 1
            }
        };
    }
}
