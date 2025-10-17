using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Transactions;
using System.Text;
using System.Text.Json;
using Xunit;

namespace StaxMcp.Tests.Unit.Tools
{
    public class GetPaymentSummaryToolTests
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

        [Fact]
        public async Task ExecuteAsync_WithValidDateRange_ReturnsPaymentSummary()
        {
            // Arrange
            var startDate = "2024-01-01";
            var endDate = "2024-01-31";
            var transactions = CreateSampleTransactions();
            var response = new TransactionListResponse { Data = transactions, Pagination = new PaginationInfo { HasNext = false } };

            _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.Is<string>(s => s == "/transactions"),
                It.Is<IDictionary<string, string>>(p =>
                    p.ContainsKey("start_date") && p["start_date"] == startDate &&
                    p.ContainsKey("end_date") && p["end_date"] == endDate),
                It.IsAny<CancellationToken>()))
                .ReturnsAsync(response);

            _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((byte[]?)null);

            // Act
            var result = await _tool.ExecuteAsync(startDate, endDate, true);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(10, result.Summary.TotalTransactions);
            Assert.Equal(5, result.Summary.SuccessfulTransactions);
            Assert.Equal(5, result.Summary.FailedTransactions);
            Assert.Equal(50.0m, result.Summary.SuccessRate);
            Assert.True(result.PaymentMethods.Count > 0);
            Assert.True(result.DailyBreakdown.Count > 0);
            Assert.True(result.TopCustomers.Count > 0);
        }

        [Fact]
        public async Task ExecuteAsync_WithCacheHit_ReturnsCachedResult()
        {
            // Arrange
            var startDate = "2024-01-01";
            var endDate = "2024-01-31";
            var cachedSummary = new PaymentSummaryResponse
            {
                Summary = new PaymentSummary { TotalTransactions = 5 },
                PaymentMethods = new List<PaymentMethodStats>(),
                DailyBreakdown = new List<DailyPaymentStats>(),
                TopCustomers = new List<CustomerPaymentStats>()
            };
            var cachedData = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(cachedSummary));

            _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(cachedData);

            // Act
            var result = await _tool.ExecuteAsync(startDate, endDate, true);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(5, result.Summary.TotalTransactions);

            // Verify API client was not called when cache hit
            _mockApiClient.Verify(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ExecuteAsync_WithPaginatedResults_AggregatesAllPages()
        {
            // Arrange
            var startDate = "2024-01-01";
            var endDate = "2024-01-31";
            var firstPageTransactions = CreateSampleTransactions().Take(5).ToList();
            var secondPageTransactions = CreateSampleTransactions().Skip(5).Take(5).ToList();

            var firstResponse = new TransactionListResponse
            {
                Data = firstPageTransactions,
                Pagination = new PaginationInfo { HasNext = true }
            };
            var secondResponse = new TransactionListResponse
            {
                Data = secondPageTransactions,
                Pagination = new PaginationInfo { HasNext = false }
            };

            _mockApiClient.SetupSequence(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
                .ReturnsAsync(firstResponse)
                .ReturnsAsync(secondResponse);

            _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((byte[]?)null);

            // Act
            var result = await _tool.ExecuteAsync(startDate, endDate, true);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(10, result.Summary.TotalTransactions);

            // Verify both API calls were made
            _mockApiClient.Verify(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Fact]
        public async Task ExecuteAsync_WithApiClientException_ThrowsException()
        {
            // Arrange
            var startDate = "2024-01-01";
            var endDate = "2024-01-31";

            _mockApiClient.Setup(x => x.GetAsync<TransactionListResponse>(
                It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
                .ThrowsAsync(new HttpRequestException("API error"));

            _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((byte[]?)null);

            // Act & Assert
            await Assert.ThrowsAsync<HttpRequestException>(() =>
                _tool.ExecuteAsync(startDate, endDate, true));
        }

        [Fact]
        public async Task ExecuteAsync_WithInvalidDateFormat_ThrowsArgumentException()
        {
            // Act & Assert
            await Assert.ThrowsAsync<ArgumentException>(() =>
                _tool.ExecuteAsync("invalid-date", "2024-01-31", true));
        }

        [Fact]
        public async Task ExecuteAsync_WithStartDateAfterEndDate_ThrowsArgumentException()
        {
            // Arrange
            var startDate = "2024-02-01";
            var endDate = "2024-01-01";

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentException>(() =>
                _tool.ExecuteAsync(startDate, endDate, true));
            // Act & Assert
            await Assert.ThrowsAsync<ArgumentException>(() =>
                _tool.ExecuteAsync("2024-01-31", "2024-01-01", true));
        }        private List<Transaction> CreateSampleTransactions()
        {
            var transactions = new List<Transaction>();
            var baseDate = new DateTime(2024, 1, 15);

            for (int i = 1; i <= 10; i++)
            {
                transactions.Add(new Transaction
                {
                    Id = "txn_" + i.ToString("D3"),
                    Total = i * 100,
                    Status = i % 2 == 0 ? "approved" : "declined",
                    Created = baseDate.AddDays(i).ToString("yyyy-MM-ddTHH:mm:ssZ"),
                    Customer = new CustomerInfo { Id = $"cus_{(i % 5) + 1:D3}" },
                    PaymentMethod = new TransactionPaymentMethod
                    {
                        Type = i % 3 == 0 ? "credit_card" : (i % 3 == 1 ? "bank_account" : "digital_wallet")
                    }
                });
            }

            return transactions;
        }
    }
}
