using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Transactions;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class GetPaymentSummaryToolTests
{
    private readonly Mock<IStaxApiClient> _mockApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetPaymentSummaryTool>> _mockLogger;
    private readonly GetPaymentSummaryTool _tool;

    public GetPaymentSummaryToolTests()
    {
        _mockApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetPaymentSummaryTool>>();
        _tool = new GetPaymentSummaryTool(_mockApiClient.Object, _mockCache.Object, _mockLogger.Object);
    }

    #region Happy Path Tests

    [Fact]
    public async Task ExecuteAsync_WithValidDateRange_ReturnsPaymentSummary()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var transactions = CreateSampleTransactions(10);
        var response = new TransactionListResponse
        {
            Data = transactions,
            Pagination = new PaginationInfo { HasNext = false }
        };

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        result.Should().NotBeNull();
        result.Summary.TotalTransactions.Should().Be(10);
        result.Summary.SuccessfulTransactions.Should().Be(5); // 50% success rate
        result.Summary.FailedTransactions.Should().Be(5);
        result.Summary.SuccessRate.Should().Be(50m);
        result.PaymentMethods.Should().NotBeEmpty();
        result.TopCustomers.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_WithIncludeFailuresFalse_ExcludesFailedTransactions()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var transactions = CreateSampleTransactions(10); // 5 approved, 5 declined
        var response = new TransactionListResponse
        {
            Data = transactions,
            Pagination = new PaginationInfo { HasNext = false }
        };

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate, includeFailures: false);

        // Assert
        result.Should().NotBeNull();
        result.Summary.TotalTransactions.Should().Be(5); // Only approved
        result.Summary.SuccessfulTransactions.Should().Be(5);
        result.Summary.FailedTransactions.Should().Be(0);
        result.Summary.SuccessRate.Should().Be(100m);
    }

    [Fact]
    public async Task ExecuteAsync_WithMultiplePages_FetchesAllTransactions()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var page1Transactions = CreateSampleTransactions(100, 0);
        var page2Transactions = CreateSampleTransactions(50, 100);

        var callCount = 0;
        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                callCount++;
                return callCount == 1
                    ? new TransactionListResponse
                    {
                        Data = page1Transactions,
                        Pagination = new PaginationInfo { HasNext = true }
                    }
                    : new TransactionListResponse
                    {
                        Data = page2Transactions,
                        Pagination = new PaginationInfo { HasNext = false }
                    };
            });

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        result.Should().NotBeNull();
        result.Summary.TotalTransactions.Should().Be(150);
        _mockApiClient.Verify(
            x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()),
            Times.Exactly(2),
            "Should fetch from API twice for paginated results");
    }

    #endregion

    #region Cache Tests

    [Fact]
    public async Task ExecuteAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var cachedSummary = new PaymentSummaryResponse
        {
            Summary = new PaymentSummary
            {
                TotalTransactions = 42,
                TotalAmount = 100000,
                AverageAmount = 2380.95m
            }
        };
        var cachedJson = JsonSerializer.Serialize(cachedSummary);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        result.Should().NotBeNull();
        result.Summary.TotalTransactions.Should().Be(42);
        result.Summary.TotalAmount.Should().Be(100000);

        _mockApiClient.Verify(
            x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()),
            Times.Never,
            "Should not call API when cached data exists");
    }

    [Fact]
    public async Task ExecuteAsync_AfterFetchingData_CachesResult()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var transactions = CreateSampleTransactions(10);
        var response = new TransactionListResponse
        {
            Data = transactions,
            Pagination = new PaginationInfo { HasNext = false }
        };

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockCache
            .Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        result.Should().NotBeNull();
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

    [Fact]
    public async Task ExecuteAsync_WhenCacheThrowsException_FetchesFromApi()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var transactions = CreateSampleTransactions(10);
        var response = new TransactionListResponse
        {
            Data = transactions,
            Pagination = new PaginationInfo { HasNext = false }
        };

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Cache unavailable"));

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        result.Should().NotBeNull();
        result.Summary.TotalTransactions.Should().Be(10);
    }

    #endregion

    #region Validation Tests

    [Theory]
    [InlineData(null, "2024-01-31")]
    [InlineData("", "2024-01-31")]
    [InlineData("   ", "2024-01-31")]
    public async Task ExecuteAsync_WithNullOrEmptyStartDate_ThrowsArgumentNullException(string? startDate, string endDate)
    {
        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            _tool.ExecuteAsync(startDate!, endDate));
    }

    [Theory]
    [InlineData("2024-01-01", null)]
    [InlineData("2024-01-01", "")]
    [InlineData("2024-01-01", "   ")]
    public async Task ExecuteAsync_WithNullOrEmptyEndDate_ThrowsArgumentNullException(string startDate, string? endDate)
    {
        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            _tool.ExecuteAsync(startDate, endDate!));
    }

    [Theory]
    [InlineData("2024/01/01", "2024-01-31")]
    [InlineData("01-01-2024", "2024-01-31")]
    [InlineData("2024-1-1", "2024-01-31")]
    [InlineData("not-a-date", "2024-01-31")]
    public async Task ExecuteAsync_WithInvalidStartDateFormat_ThrowsArgumentException(string startDate, string endDate)
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            _tool.ExecuteAsync(startDate, endDate));
        Assert.Contains("YYYY-MM-DD", exception.Message);
    }

    [Theory]
    [InlineData("2024-01-01", "2024/01/31")]
    [InlineData("2024-01-01", "31-01-2024")]
    [InlineData("2024-01-01", "2024-1-31")]
    public async Task ExecuteAsync_WithInvalidEndDateFormat_ThrowsArgumentException(string startDate, string endDate)
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            _tool.ExecuteAsync(startDate, endDate));
        Assert.Contains("YYYY-MM-DD", exception.Message);
    }

    [Fact]
    public async Task ExecuteAsync_WithStartDateAfterEndDate_ThrowsArgumentException()
    {
        // Arrange
        var startDate = "2024-01-31";
        var endDate = "2024-01-01";

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            _tool.ExecuteAsync(startDate, endDate));
        Assert.Contains("cannot be after", exception.Message);
    }

    [Fact]
    public async Task ExecuteAsync_WithFutureStartDate_ThrowsArgumentException()
    {
        // Arrange
        var futureDate = DateTime.UtcNow.Date.AddDays(1).ToString("yyyy-MM-dd");
        var endDate = DateTime.UtcNow.Date.AddDays(2).ToString("yyyy-MM-dd");

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            _tool.ExecuteAsync(futureDate, endDate));
        Assert.Contains("cannot be in the future", exception.Message);
    }

    [Fact]
    public async Task ExecuteAsync_WithDateRangeExceeding365Days_ThrowsArgumentException()
    {
        // Arrange
        var startDate = "2023-01-01";
        var endDate = "2024-01-02"; // 367 days

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            _tool.ExecuteAsync(startDate, endDate));
        Assert.Contains("cannot exceed 365 days", exception.Message);
    }

    #endregion

    #region Analytics Tests

    [Fact]
    public async Task ExecuteAsync_GeneratesCorrectPaymentMethodDistribution()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var transactions = new List<Transaction>
        {
            CreateTransaction("txn_001", 1000, "approved", "credit_card"),
            CreateTransaction("txn_002", 2000, "approved", "credit_card"),
            CreateTransaction("txn_003", 3000, "approved", "bank_account"),
            CreateTransaction("txn_004", 4000, "declined", "credit_card") // Should not count in payment methods
        };
        var response = new TransactionListResponse
        {
            Data = transactions,
            Pagination = new PaginationInfo { HasNext = false }
        };

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        result.PaymentMethods.Should().HaveCount(2);

        var creditCardStats = result.PaymentMethods.First(pm => pm.Method == "credit_card");
        creditCardStats.TransactionCount.Should().Be(2);
        creditCardStats.TotalAmount.Should().Be(3000);
        creditCardStats.Percentage.Should().Be(66.67m);

        var bankAccountStats = result.PaymentMethods.First(pm => pm.Method == "bank_account");
        bankAccountStats.TransactionCount.Should().Be(1);
        bankAccountStats.TotalAmount.Should().Be(3000);
        bankAccountStats.Percentage.Should().Be(33.33m);
    }

    [Fact]
    public async Task ExecuteAsync_GeneratesCorrectDailyBreakdown()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-03";

        var transactions = new List<Transaction>
        {
            new() { Id = "txn_001", Total = 1000, Status = "approved", Created = "2024-01-01T10:00:00Z",
                    Customer = new CustomerInfo { Id = "cus_001" }, PaymentMethod = new TransactionPaymentMethod { Type = "credit_card" } },
            new() { Id = "txn_002", Total = 2000, Status = "approved", Created = "2024-01-01T14:00:00Z",
                    Customer = new CustomerInfo { Id = "cus_002" }, PaymentMethod = new TransactionPaymentMethod { Type = "credit_card" } },
            new() { Id = "txn_003", Total = 3000, Status = "declined", Created = "2024-01-02T10:00:00Z",
                    Customer = new CustomerInfo { Id = "cus_003" }, PaymentMethod = new TransactionPaymentMethod { Type = "credit_card" } },
            new() { Id = "txn_004", Total = 4000, Status = "approved", Created = "2024-01-03T10:00:00Z",
                    Customer = new CustomerInfo { Id = "cus_004" }, PaymentMethod = new TransactionPaymentMethod { Type = "credit_card" } }
        };

        var response = new TransactionListResponse
        {
            Data = transactions,
            Pagination = new PaginationInfo { HasNext = false }
        };

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        // Implementation generates breakdown for all days in range with transaction count > 0
        result.DailyBreakdown.Should().HaveCountGreaterThanOrEqualTo(3);

        // Verify day 1
        var day1 = result.DailyBreakdown.FirstOrDefault(d => d.Date == "2024-01-01");
        day1.Should().NotBeNull();
        day1!.TransactionCount.Should().Be(2);
        day1.TotalAmount.Should().Be(3000);
        day1.SuccessfulCount.Should().Be(2);
        day1.SuccessRate.Should().Be(100m);

        // Verify day 2
        var day2 = result.DailyBreakdown.FirstOrDefault(d => d.Date == "2024-01-02");
        day2.Should().NotBeNull();
        day2!.TransactionCount.Should().Be(1);
        day2.TotalAmount.Should().Be(3000);
        day2.SuccessfulCount.Should().Be(0);
        day2.SuccessRate.Should().Be(0m);

        // Verify day 3
        var day3 = result.DailyBreakdown.FirstOrDefault(d => d.Date == "2024-01-03");
        day3.Should().NotBeNull();
        day3!.TransactionCount.Should().Be(1);
        day3.TotalAmount.Should().Be(4000);
        day3.SuccessfulCount.Should().Be(1);
        day3.SuccessRate.Should().Be(100m);
    }

    [Fact]
    public async Task ExecuteAsync_GeneratesTopCustomers_LimitedTo10()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var transactions = CreateSampleTransactions(50); // Creates 10 different customers
        var response = new TransactionListResponse
        {
            Data = transactions,
            Pagination = new PaginationInfo { HasNext = false }
        };

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        result.TopCustomers.Should().HaveCountLessThanOrEqualTo(10);
        result.TopCustomers.Should().AllSatisfy(customer =>
        {
            customer.CustomerId.Should().NotBeNullOrEmpty();
            customer.TransactionCount.Should().BeGreaterThan(0);
            customer.TotalAmount.Should().BeGreaterThan(0);
        });
    }

    #endregion

    #region Error Handling Tests

    [Fact]
    public async Task ExecuteAsync_WhenApiThrowsException_PropagatesException()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("API unavailable"));

        // Act & Assert
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            _tool.ExecuteAsync(startDate, endDate));
    }

    [Fact]
    public async Task ExecuteAsync_WithEmptyTransactionList_ReturnsZeroStats()
    {
        // Arrange
        var startDate = "2024-01-01";
        var endDate = "2024-01-31";
        var response = new TransactionListResponse
        {
            Data = new List<Transaction>(),
            Pagination = new PaginationInfo { HasNext = false }
        };

        _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Act
        var result = await _tool.ExecuteAsync(startDate, endDate);

        // Assert
        result.Should().NotBeNull();
        result.Summary.TotalTransactions.Should().Be(0);
        result.Summary.TotalAmount.Should().Be(0);
        result.Summary.SuccessRate.Should().Be(0m);
        result.PaymentMethods.Should().BeEmpty();
        result.TopCustomers.Should().BeEmpty();
    }

    #endregion

    #region Helper Methods

    private static List<Transaction> CreateSampleTransactions(int count, int startIndex = 0) =>
        TestDataBuilder.CreateSampleTransactions(count, startIndex);

    private static Transaction CreateTransaction(string id, int total, string status, string paymentMethodType)
    {
        return new Transaction
        {
            Id = id,
            Total = total,
            Status = status,
            Created = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            Customer = new CustomerInfo
            {
                Id = "cus_001",
                FirstName = "John",
                LastName = "Doe",
                Email = "john@example.com"
            },
            PaymentMethod = new TransactionPaymentMethod
            {
                Type = paymentMethodType
            }
        };
    }

    private static Transaction CreateTransactionWithDate(string id, int total, string status, DateTime date)
    {
        return new Transaction
        {
            Id = id,
            Total = total,
            Status = status,
            Created = date.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            Customer = new CustomerInfo
            {
                Id = "cus_001",
                FirstName = "John",
                LastName = "Doe",
                Email = "john@example.com"
            },
            PaymentMethod = new TransactionPaymentMethod
            {
                Type = "credit_card"
            }
        };
    }

    #endregion
}

