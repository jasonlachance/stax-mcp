using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tests.Integration.Fixtures;
using StaxMcp.Tools.Transactions;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace StaxMcp.Tests.Integration.Tools;

/// <summary>
/// Integration tests for GetPaymentSummaryTool using WireMock.
/// Tests payment summary analytics, aggregation, and error handling.
/// </summary>
public sealed class GetPaymentSummaryToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly GetPaymentSummaryTool _tool;

    public GetPaymentSummaryToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;
        _cache = TestHelpers.CreateTestCache();

        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        var logger = loggerFactory.CreateLogger<GetPaymentSummaryTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);
        _tool = new GetPaymentSummaryTool(_apiClient, _cache, logger);
    }

    [Fact]
    public async Task ExecuteAsync_WithDefaultParameters_ReturnsPaymentSummary()
    {
        // Arrange
        var transactions = new[]
        {
            new { id = "txn_001", total = 15000, status = "approved", created = "2025-10-15T10:00:00Z",
                  customer = new { id = "cus_001" }, payment_method = new { method = "credit_card" } },
            new { id = "txn_002", total = 22500, status = "approved", created = "2025-10-14T14:30:00Z",
                  customer = new { id = "cus_002" }, payment_method = new { method = "bank_account" } },
            new { id = "txn_003", total = 10000, status = "declined", created = "2025-10-13T09:15:00Z",
                  customer = new { id = "cus_001" }, payment_method = new { method = "digital_wallet" } }
        };

        _fixture.Server
            .Given(Request.Create().WithPath("/transactions").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = transactions,
                    pagination = new { current_page = 1, per_page = 100, total = 3, has_next = false }
                })));

        // Act
        var result = await _tool.ExecuteAsync("2025-10-01", "2025-10-31");

        // Assert
        result.Should().NotBeNull();
        result.Summary.TotalTransactions.Should().Be(3);
        result.Summary.SuccessfulTransactions.Should().Be(2);
        result.Summary.FailedTransactions.Should().Be(1);
        result.Summary.TotalAmount.Should().Be(47500); // $150 + $225 + $100 in cents
        result.Summary.SuccessfulAmount.Should().Be(37500); // $150 + $225 in cents
    }

    [Fact]
    public async Task ExecuteAsync_FilterByDateRange_ReturnsFilteredSummary()
    {
        // Arrange
        var transactions = new[]
        {
            new { id = "txn_oct", total = 35000, status = "approved", created = "2025-10-20T10:00:00Z",
                  customer = new { id = "cus_001" }, payment_method = new { method = "credit_card" } }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("page", "1")
                .WithParam("per_page", "100")
                .WithParam("start_date", "2025-10-01")
                .WithParam("end_date", "2025-10-31")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = transactions,
                    pagination = new { current_page = 1, per_page = 100, total = 1, has_next = false }
                })));

        // Act
        var result = await _tool.ExecuteAsync("2025-10-01", "2025-10-31");

        // Assert
        result.Summary.TotalTransactions.Should().Be(1);
        result.Summary.TotalAmount.Should().Be(35000); // $350 in cents
    }

    [Fact]
    public async Task ExecuteAsync_GroupsByPaymentMethod_ReturnsMethodBreakdown()
    {
        // Arrange
        var transactions = new[]
        {
            new { id = "txn_001", total = 15000, status = "approved", payment_method = new { method = "credit_card" } },
            new { id = "txn_002", total = 20000, status = "approved", payment_method = new { method = "credit_card" } },
            new { id = "txn_003", total = 12000, status = "approved", payment_method = new { method = "bank_account" } }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("page", "1")
                .WithParam("per_page", "100")
                .WithParam("start_date", "2025-10-01")
                .WithParam("end_date", "2025-10-31")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = transactions,
                    pagination = new { current_page = 1, per_page = 100, total = 3, has_next = false }
                })));

        // Act
        var result = await _tool.ExecuteAsync("2025-10-01", "2025-10-31");

        // Assert
        result.PaymentMethods.Should().NotBeEmpty();
        result.PaymentMethods.Should().Contain(pm => pm.Method == "credit_card");
        result.PaymentMethods.Should().Contain(pm => pm.Method == "bank_account");

        var creditCard = result.PaymentMethods.First(pm => pm.Method == "credit_card");
        creditCard.TransactionCount.Should().Be(2);
        creditCard.TotalAmount.Should().Be(35000); // $150 + $200 in cents
    }

    [Fact]
    public async Task ExecuteAsync_WhenUnauthorized_ThrowsException()
    {
        // Arrange
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("page", "1")
                .WithParam("per_page", "100")
                .WithParam("start_date", "2025-10-01")
                .WithParam("end_date", "2025-10-31")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(401)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { error = "UNAUTHORIZED" })));

        // Act & Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await _tool.ExecuteAsync("2025-10-01", "2025-10-31"));
    }    public void Dispose()
    {
        _fixture.Server.ResetLogEntries();
        _fixture.Server.ResetMappings();
    }
}
