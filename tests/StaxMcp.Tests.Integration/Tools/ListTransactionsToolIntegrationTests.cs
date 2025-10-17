using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tests.Integration.Fixtures;
using StaxMcp.Tools.Transactions;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace StaxMcp.Tests.Integration.Tools;

/// <summary>
/// Integration tests for ListTransactionsTool using WireMock to simulate Stax API.
/// Tests real HTTP communication, pagination, filtering, and response parsing.
/// </summary>
public sealed class ListTransactionsToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly ListTransactionsTool _tool;
    private readonly ILogger<ListTransactionsTool> _logger;

    public ListTransactionsToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;

        // Setup distributed cache (in-memory for testing)
        _cache = TestHelpers.CreateTestCache();

        // Setup logger
        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        _logger = loggerFactory.CreateLogger<ListTransactionsTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        // Create API client pointing to WireMock server
        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);

        // Create tool under test
        _tool = new ListTransactionsTool(_apiClient, _cache, _logger);
    }

    #region Pagination Tests

    [Fact]
    public async Task ListTransactionsAsync_WithDefaultParams_ReturnsFirstPage()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "txn_001", total = 5000, status = "approved", created_at = "2025-01-15T10:30:00Z" },
                new { id = "txn_002", total = 10000, status = "pending", created_at = "2025-01-15T11:00:00Z" },
                new { id = "txn_003", total = 7500, status = "approved", created_at = "2025-01-15T12:00:00Z" }
            },
            pagination = new
            {
                current_page = 1,
                per_page = 20,
                total = 3,
                total_pages = 1,
                has_next = false,
                has_previous = false
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("page", "1")
                .WithParam("per_page", "20")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListTransactionsAsync();

        // Assert
        result.Should().Contain("txn_001");
        result.Should().Contain("txn_002");
        result.Should().Contain("txn_003");
        // Parse JSON to verify structure (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("pagination").GetProperty("total").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task ListTransactionsAsync_WithCustomPageSize_UsesSpecifiedSize()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "txn_001", total = 5000 },
                new { id = "txn_002", total = 10000 }
            },
            pagination = new
            {
                current_page = 1,
                per_page = 2,
                total = 10,
                total_pages = 5,
                has_next = true,
                has_previous = false
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("page", "1")
                .WithParam("per_page", "2")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListTransactionsAsync(pageSize: 2);

        // Assert
        result.Should().Contain("txn_001");
        result.Should().Contain("txn_002");
        // Parse JSON to verify pagination (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("pagination").GetProperty("per_page").GetInt32().Should().Be(2);
        json.RootElement.GetProperty("pagination").GetProperty("total_pages").GetInt32().Should().Be(5);

        // Verify correct query parameters
        var requests = _fixture.Server.LogEntries;
        requests.Should().HaveCount(1);
        var queryParams = requests.First().RequestMessage.Query;
        queryParams.Should().Contain(kv => kv.Key == "per_page" && kv.Value.First() == "2");
    }

    [Fact]
    public async Task ListTransactionsAsync_WithEmptyResult_ReturnsEmptyData()
    {
        // Arrange
        var expectedResponse = new
        {
            data = Array.Empty<object>(),
            pagination = new
            {
                current_page = 1,
                per_page = 20,
                total = 0,
                total_pages = 0,
                has_next = false,
                has_previous = false
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListTransactionsAsync();

        // Assert
        // Parse JSON to verify structure (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("pagination").GetProperty("total").GetInt32().Should().Be(0);
        json.RootElement.GetProperty("data").GetArrayLength().Should().Be(0);
    }

    #endregion

    #region Filter Tests

    [Fact]
    public async Task ListTransactionsAsync_WithCustomerId_AppliesCustomerFilter()
    {
        // Arrange
        var customerId = "cus_test_001";
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "txn_001", customer_id = customerId, total = 5000 }
            },
            pagination = new
            {
                current_page = 1,
                per_page = 20,
                total = 1,
                total_pages = 1,
                has_next = false,
                has_previous = false
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("customer_id", customerId)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListTransactionsAsync(customerId: customerId);

        // Assert
        result.Should().Contain("txn_001");
        // Note: customer_id is a filter parameter, not necessarily in the response data
        // Verify filter was applied via query params
        var requests = _fixture.Server.LogEntries;
        requests.Should().HaveCount(1);
        var queryParams = requests.First().RequestMessage.Query;
        queryParams.Should().Contain(kv => kv.Key == "customer_id" && kv.Value.First() == customerId);
    }

    [Fact]
    public async Task ListTransactionsAsync_WithStatusFilter_AppliesStatusFilter()
    {
        // Arrange
        var status = "approved"; // Use valid status value
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "txn_001", status = "approved", total = 5000 },
                new { id = "txn_002", status = "approved", total = 7500 }
            },
            pagination = new
            {
                current_page = 1,
                per_page = 20,
                total = 2,
                total_pages = 1,
                has_next = false,
                has_previous = false
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("status", status)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListTransactionsAsync(status: status);

        // Assert
        result.Should().Contain("txn_001");
        result.Should().Contain("txn_002");
        result.Should().Contain("approved"); // Parse JSON to verify
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("data")[0].GetProperty("status").GetString().Should().Be("approved");

        // Verify filter was applied
        var requests = _fixture.Server.LogEntries;
        var queryParams = requests.First().RequestMessage.Query;
        queryParams.Should().Contain(kv => kv.Key == "status" && kv.Value.First() == status);
    }

    [Fact]
    public async Task ListTransactionsAsync_WithDateRange_AppliesDateFilters()
    {
        // Arrange
        var startDate = "2025-01-01";
        var endDate = "2025-01-31";
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "txn_001", created_at = "2025-01-15T10:00:00Z", total = 5000 }
            },
            pagination = new { page = 1, per_page = 100, total_count = 1, total_pages = 1 }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("start_date", startDate)
                .WithParam("end_date", endDate)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListTransactionsAsync(startDate: startDate, endDate: endDate);

        // Assert
        result.Should().Contain("txn_001");

        // Verify date filters were applied
        var requests = _fixture.Server.LogEntries;
        var queryParams = requests.First().RequestMessage.Query;
        queryParams.Should().Contain(kv => kv.Key == "start_date" && kv.Value.First() == startDate);
        queryParams.Should().Contain(kv => kv.Key == "end_date" && kv.Value.First() == endDate);
    }

    [Fact]
    public async Task ListTransactionsAsync_WithMultipleFilters_CombinesFilters()
    {
        // Arrange
        var customerId = "cus_test_001";
        var status = "approved"; // Use valid status value
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "txn_001", customer_id = customerId, status = "approved", total = 5000 }
            },
            pagination = new
            {
                current_page = 1,
                per_page = 20,
                total = 1,
                total_pages = 1,
                has_next = false,
                has_previous = false
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("customer_id", customerId)
                .WithParam("status", status)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListTransactionsAsync(customerId: customerId, status: status);

        // Assert
        result.Should().Contain("txn_001");

        // Verify both filters were applied
        var requests = _fixture.Server.LogEntries;
        var queryParams = requests.First().RequestMessage.Query;
        queryParams.Should().Contain(kv => kv.Key == "customer_id" && kv.Value.First() == customerId);
        queryParams.Should().Contain(kv => kv.Key == "status" && kv.Value.First() == status);
    }

    #endregion

    #region Error Response Tests

    [Fact]
    public async Task ListTransactionsAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(401)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    error = "Unauthorized",
                    message = "Invalid API key"
                })));

        // Act
        var result = await _tool.ListTransactionsAsync();

        // Assert
        result.Should().Contain("UNAUTHORIZED");
        result.Should().Contain("Authentication failed - check API key configuration"); // Actual error message from tool
    }

    [Fact]
    public async Task ListTransactionsAsync_WhenServerError_ReturnsInternalError()
    {
        // Arrange
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500)
                .WithBody("Internal Server Error"));

        // Act
        var result = await _tool.ListTransactionsAsync();

        // Assert
        result.Should().Contain("INTERNAL_ERROR");
        result.Should().Contain("error");
    }

    #endregion

    #region Cache Behavior Tests

    [Fact]
    public async Task ListTransactionsAsync_WithDifferentFilters_UsesDifferentCacheKeys()
    {
        // Arrange
        var response1 = new
        {
            data = new[] { new { id = "txn_001", status = "approved" } },
            pagination = new
            {
                current_page = 1,
                per_page = 20,
                total = 1,
                total_pages = 1,
                has_next = false,
                has_previous = false
            }
        };

        var response2 = new
        {
            data = new[] { new { id = "txn_002", status = "pending" } },
            pagination = new
            {
                current_page = 1,
                per_page = 20,
                total = 1,
                total_pages = 1,
                has_next = false,
                has_previous = false
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("status", "approved")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody(JsonSerializer.Serialize(response1)));

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/transactions")
                .WithParam("status", "pending")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody(JsonSerializer.Serialize(response2)));

        // Act
        var result1 = await _tool.ListTransactionsAsync(status: "approved");
        var result2 = await _tool.ListTransactionsAsync(status: "pending");

        // Assert - Both should return different results
        result1.Should().Contain("txn_001");
        result1.Should().Contain("approved");

        result2.Should().Contain("txn_002");
        result2.Should().Contain("pending");

        // Verify both API calls were made (different cache keys)
        _fixture.Server.LogEntries.Should().HaveCount(2);
    }

    #endregion

    public void Dispose()
    {
        _fixture.Server.Reset();
        GC.SuppressFinalize(this);
    }
}
