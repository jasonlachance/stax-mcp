using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tests.Integration.Fixtures;
using StaxMcp.Tools.Invoices;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace StaxMcp.Tests.Integration.Tools;

/// <summary>
/// Integration tests for GetInvoiceSummaryTool using WireMock.
/// Tests invoice analytics including AR aging, payment rates, and customer breakdowns.
/// </summary>
public sealed class GetInvoiceSummaryToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly GetInvoiceSummaryTool _tool;

    public GetInvoiceSummaryToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;
        _cache = TestHelpers.CreateTestCache();

        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        var logger = loggerFactory.CreateLogger<GetInvoiceSummaryTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);
        _tool = new GetInvoiceSummaryTool(_apiClient, _cache, logger);
    }

    [Fact]
    public async Task GetInvoiceSummaryAsync_WithDefaultParameters_ReturnsComprehensiveSummary()
    {
        // Arrange
        var invoices = new object[]
        {
            new { id = "inv_001", customer_id = "cus_001", total = 50000, status = "paid",
                  created_at = "2025-10-15T10:00:00Z", paid_at = "2025-10-20T10:00:00Z" },
            new { id = "inv_002", customer_id = "cus_002", total = 25000, status = "sent",
                  created_at = "2025-10-14T14:30:00Z" },
            new { id = "inv_003", customer_id = "cus_001", total = 30000, status = "paid",
                  created_at = "2025-10-13T09:15:00Z", paid_at = "2025-10-18T12:00:00Z" }
        };        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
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
                    data = invoices,
                    pagination = new { current_page = 1, per_page = 100, total = 3, has_next = false }
                })));

        // Act
        var result = await _tool.GetInvoiceSummaryAsync("2025-10-01", "2025-10-31");

        // Assert
        result.Should().NotBeNull();
        result.Summary.TotalInvoices.Should().Be(3);
        result.Summary.TotalAmount.Should().Be(105000); // cents
        result.Summary.PaidInvoices.Should().Be(2);
        result.Summary.PaidAmount.Should().Be(80000); // $500 + $300 in cents
        result.Summary.UnpaidInvoices.Should().Be(1);
        result.Summary.OutstandingAmount.Should().Be(25000);
    }

    [Fact]
    public async Task GetInvoiceSummaryAsync_CalculatesPaymentRate_Correctly()
    {
        // Arrange - 3 paid out of 5 total = 60% payment rate
        var invoices = new object[]
        {
            new { id = "inv_001", customer_id = "cus_001", total = 10000, status = "paid", created_at = "2025-10-15T10:00:00Z", paid_at = "2025-10-20T10:00:00Z" },
            new { id = "inv_002", customer_id = "cus_002", total = 20000, status = "sent", created_at = "2025-10-14T14:30:00Z" },
            new { id = "inv_003", customer_id = "cus_001", total = 15000, status = "paid", created_at = "2025-10-13T09:15:00Z", paid_at = "2025-10-19T09:00:00Z" },
            new { id = "inv_004", customer_id = "cus_003", total = 12000, status = "sent", created_at = "2025-10-12T11:00:00Z" },
            new { id = "inv_005", customer_id = "cus_002", total = 18000, status = "paid", created_at = "2025-10-11T08:30:00Z", paid_at = "2025-10-22T14:00:00Z" }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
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
                    data = invoices,
                    pagination = new { current_page = 1, per_page = 100, total = 5, has_next = false }
                })));

        // Act
        var result = await _tool.GetInvoiceSummaryAsync("2025-10-01", "2025-10-31");

        // Assert
        result.Summary.TotalInvoices.Should().Be(5);
        result.Summary.PaidInvoices.Should().Be(3);
        result.Summary.PaymentRate.Should().Be(60.0m); // 3/5 = 60%
    }

    [Fact]
    public async Task GetInvoiceSummaryAsync_GroupsByStatus_ReturnsStatusDistribution()
    {
        // Arrange
        var invoices = new[]
        {
            new { id = "inv_001", customer_id = "cus_001", total = 25000, status = "paid", created_at = "2025-10-15T10:00:00Z" },
            new { id = "inv_002", customer_id = "cus_002", total = 15000, status = "sent", created_at = "2025-10-14T14:30:00Z" },
            new { id = "inv_003", customer_id = "cus_003", total = 30000, status = "paid", created_at = "2025-10-13T09:15:00Z" },
            new { id = "inv_004", customer_id = "cus_001", total = 20000, status = "draft", created_at = "2025-10-12T11:00:00Z" }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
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
                    data = invoices,
                    pagination = new { current_page = 1, per_page = 100, total = 4, has_next = false }
                })));

        // Act
        var result = await _tool.GetInvoiceSummaryAsync("2025-10-01", "2025-10-31");

        // Assert
        result.StatusDistribution.Should().NotBeEmpty();
        result.StatusDistribution.Should().Contain(s => s.Status == "paid");
        result.StatusDistribution.Should().Contain(s => s.Status == "sent");
        result.StatusDistribution.Should().Contain(s => s.Status == "draft");
    }

    [Fact]
    public async Task GetInvoiceSummaryAsync_WithMultiplePages_AggregatesAllPages()
    {
        // Arrange - Page 1
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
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
                    data = new[] { new { id = "inv_page1", customer_id = "cus_001", total = 10000, status = "paid", created_at = "2025-10-15T10:00:00Z" } },
                    pagination = new { current_page = 1, per_page = 1, total = 2, has_next = true }
                })));

        // Page 2
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
                .WithParam("page", "2")
                .WithParam("per_page", "100")
                .WithParam("start_date", "2025-10-01")
                .WithParam("end_date", "2025-10-31")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    data = new[] { new { id = "inv_page2", customer_id = "cus_002", total = 15000, status = "sent", created_at = "2025-10-14T14:30:00Z" } },
                    pagination = new { current_page = 2, per_page = 1, total = 2, has_next = false }
                })));

        // Act
        var result = await _tool.GetInvoiceSummaryAsync("2025-10-01", "2025-10-31");

        // Assert
        result.Summary.TotalInvoices.Should().Be(2);
        result.Summary.TotalAmount.Should().Be(25000); // $100 + $150 in cents
    }

    [Fact]
    public async Task GetInvoiceSummaryAsync_WhenUnauthorized_ThrowsException()
    {
        // Arrange
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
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
            await _tool.GetInvoiceSummaryAsync("2025-10-01", "2025-10-31"));
    }

    public void Dispose()
    {
        _fixture.Server.ResetLogEntries();
        _fixture.Server.ResetMappings();
    }
}
