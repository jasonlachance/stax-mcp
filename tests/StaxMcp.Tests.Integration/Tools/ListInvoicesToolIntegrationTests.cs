using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tests.Integration.Fixtures;
using StaxMcp.Tools.Invoices;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace StaxMcp.Tests.Integration.Tools;

/// <summary>
/// Integration tests for ListInvoicesTool using WireMock to simulate Stax API.
/// Tests invoice listing with pagination, filtering, and error handling.
/// </summary>
public sealed class ListInvoicesToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly ListInvoicesTool _tool;
    private readonly ILogger<ListInvoicesTool> _logger;

    public ListInvoicesToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;
        _cache = TestHelpers.CreateTestCache();

        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        _logger = loggerFactory.CreateLogger<ListInvoicesTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);
        _tool = new ListInvoicesTool(_apiClient, _cache, _logger);
    }

    [Fact]
    public async Task ListInvoicesAsync_WithDefaultParameters_ReturnsInvoiceList()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "inv_001", customer_id = "cus_001", total = 50000, status = "paid", created_at = "2025-10-15T10:00:00Z" },
                new { id = "inv_002", customer_id = "cus_002", total = 25000, status = "sent", created_at = "2025-10-14T14:30:00Z" }
            },
            pagination = new { current_page = 1, per_page = 20, total = 2, has_next = false }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
                .WithParam("page", "1")
                .WithParam("per_page", "20")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        result.Should().NotBeNullOrEmpty();
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("data").GetArrayLength().Should().Be(2);
        json.RootElement.GetProperty("data")[0].GetProperty("id").GetString().Should().Be("inv_001");
    }

    [Fact]
    public async Task ListInvoicesAsync_WithPagination_ReturnsCorrectPage()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new[] { new { id = "inv_003", customer_id = "cus_003", total = 15000, status = "draft", created_at = "2025-10-13T09:00:00Z" } },
            pagination = new { current_page = 2, per_page = 25, total = 3, has_next = false, has_previous = true }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
                .WithParam("page", "2")
                .WithParam("per_page", "25")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListInvoicesAsync(page: 2, pageSize: 25);

        // Assert
        result.Should().Contain("inv_003");
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("pagination").GetProperty("current_page").GetInt32().Should().Be(2);
        json.RootElement.GetProperty("pagination").GetProperty("has_previous").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task ListInvoicesAsync_FilterByStatus_ReturnsFilteredResults()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "inv_001", customer_id = "cus_001", total = 50000, status = "paid", paid_at = "2025-10-16T12:00:00Z" },
                new { id = "inv_004", customer_id = "cus_004", total = 30000, status = "paid", paid_at = "2025-10-15T10:30:00Z" }
            },
            pagination = new { current_page = 1, per_page = 20, total = 2, has_next = false }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
                .WithParam("page", "1")
                .WithParam("per_page", "20")
                .WithParam("status", "paid")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListInvoicesAsync(status: "paid");

        // Assert
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("data").EnumerateArray()
            .Should().AllSatisfy(invoice => invoice.GetProperty("status").GetString().Should().Be("paid"));
    }

    [Fact]
    public async Task ListInvoicesAsync_FilterByCustomer_ReturnsCustomerInvoices()
    {
        // Arrange
        var customerId = "cus_001";
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "inv_001", customer_id = customerId, total = 50000, status = "paid" },
                new { id = "inv_005", customer_id = customerId, total = 12000, status = "sent" }
            },
            pagination = new { current_page = 1, per_page = 20, total = 2, has_next = false }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
                .WithParam("page", "1")
                .WithParam("per_page", "20")
                .WithParam("customer_id", customerId)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListInvoicesAsync(customerId: customerId);

        // Assert
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("data").EnumerateArray()
            .Should().AllSatisfy(invoice => invoice.GetProperty("customer_id").GetString().Should().Be(customerId));
    }

    [Fact]
    public async Task ListInvoicesAsync_FilterByDateRange_ReturnsInvoicesInRange()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "inv_oct01", created_at = "2025-10-15T10:00:00Z", total = 25000 },
                new { id = "inv_oct02", created_at = "2025-10-20T14:00:00Z", total = 18000 }
            },
            pagination = new { current_page = 1, per_page = 20, total = 2, has_next = false }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
                .WithParam("page", "1")
                .WithParam("per_page", "20")
                .WithParam("start_date", "2025-10-01")
                .WithParam("end_date", "2025-10-31")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListInvoicesAsync(startDate: "2025-10-01", endDate: "2025-10-31");

        // Assert
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("data").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task ListInvoicesAsync_WhenUnauthorized_ReturnsErrorMessage()
    {
        // Arrange
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/invoices")
                .WithParam("page", "1")
                .WithParam("per_page", "20")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(401)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new { error = "UNAUTHORIZED", message = "Authentication failed" })));

        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        result.Should().Contain("error");
    }

    [Fact]
    public async Task ListInvoicesAsync_WhenCached_DoesNotCallApi()
    {
        // Arrange
        var cacheKey = "invoices:p1:s20";
        var cachedResponse = new
        {
            data = new[] { new { id = "inv_cached" } },
            pagination = new { current_page = 1, per_page = 20, total = 1, has_next = false }
        };
        var cachedJson = JsonSerializer.Serialize(cachedResponse, new JsonSerializerOptions { WriteIndented = true });
        await _cache.SetStringAsync(cacheKey, cachedJson);

        // Act
        var result = await _tool.ListInvoicesAsync();

        // Assert
        result.Should().Contain("inv_cached");
        _fixture.Server.LogEntries.Should().BeEmpty(); // No API call made
    }

    public void Dispose()
    {
        _fixture.Server.ResetLogEntries();
        _fixture.Server.ResetMappings();
    }
}
