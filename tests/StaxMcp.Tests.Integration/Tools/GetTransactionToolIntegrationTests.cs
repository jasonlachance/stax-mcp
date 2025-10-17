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
/// Integration tests for GetTransactionTool using WireMock to simulate Stax API.
/// Tests real HTTP communication, response parsing, and error handling.
/// </summary>
public sealed class GetTransactionToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly GetTransactionTool _tool;
    private readonly ILogger<GetTransactionTool> _logger;

    public GetTransactionToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;

        // Setup distributed cache (in-memory for testing)
        _cache = TestHelpers.CreateTestCache();

        // Setup logger
        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        _logger = loggerFactory.CreateLogger<GetTransactionTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        // Create API client pointing to WireMock server
        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);

        // Create tool under test
        _tool = new GetTransactionTool(_apiClient, _cache, _logger);
    }

    #region Successful Response Tests

    [Fact]
    public async Task GetTransactionAsync_WithValidId_ReturnsTransactionFromApi()
    {
        // Arrange
        var transactionId = "txn_integration_test_001";
        var expectedResponse = new
        {
            id = transactionId,
            total = 5000,
            status = "approved",
            type = "sale",
            created_at = "2025-10-15T10:30:00Z",
            updated_at = "2025-10-15T10:30:00Z",
            payment_method_id = "pm_test_001",
            customer_id = "cus_test_001",
            is_voided = false,
            is_refunded = false,
            is_refundable = true,
            method = "card",
            authorized_amount = 5000,
            last_four = "4242",
            card_brand = "visa"
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/transaction/{transactionId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        result.Should().NotBeNullOrEmpty();
        result.Should().Contain(transactionId);
        // Parse JSON to verify structure (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("total").GetInt32().Should().Be(5000);
        json.RootElement.GetProperty("status").GetString().Should().Be("approved");
    }

    [Fact]
    public async Task GetTransactionAsync_WithCachedData_DoesNotCallApi()
    {
        // Arrange
        var transactionId = "txn_cached_001";
        var cachedTransaction = new
        {
            id = transactionId,
            total = 3000,
            status = "approved"
        };

        // Pre-populate cache
        var cacheKey = $"transaction:{transactionId}";
        await _cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(cachedTransaction));

        // Setup WireMock to fail if called (should not be called)
        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/transaction/{transactionId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert - Should return cached data, not call API
        result.Should().Contain(transactionId);
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("total").GetInt32().Should().Be(3000);

        // Verify API was not called
        _fixture.Server.LogEntries.Should().BeEmpty();
    }

    #endregion

    #region Error Response Tests

    [Fact]
    public async Task GetTransactionAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var transactionId = "txn_not_found";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/transaction/{transactionId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(404)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    error = "Transaction not found",
                    code = "NOT_FOUND"
                })));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        result.Should().Contain("NOT_FOUND");
        result.Should().Contain("Transaction not found");
    }

    [Fact]
    public async Task GetTransactionAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var transactionId = "txn_unauthorized";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/transaction/{transactionId}")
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
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        result.Should().Contain("UNAUTHORIZED");
        result.Should().Contain("Authentication failed");
    }

    [Fact]
    public async Task GetTransactionAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        var transactionId = "txn_rate_limited";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/transaction/{transactionId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(429)
                .WithHeader("Content-Type", "application/json")
                .WithHeader("Retry-After", "60")
                .WithBody(JsonSerializer.Serialize(new
                {
                    error = "Rate limit exceeded",
                    message = "Too many requests"
                })));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        result.Should().Contain("RATE_LIMIT_EXCEEDED");
        result.Should().Contain("Rate limit exceeded");
    }

    [Fact]
    public async Task GetTransactionAsync_WhenServerError_ReturnsInternalError()
    {
        // Arrange
        var transactionId = "txn_server_error";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/transaction/{transactionId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    error = "Internal server error"
                })));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert
        result.Should().Contain("INTERNAL_ERROR");
        result.Should().Contain("error");
    }

    #endregion

    #region Pagination and Complex Response Tests

    [Fact]
    public async Task GetTransactionAsync_WithCompleteTransactionData_ParsesAllFields()
    {
        // Arrange
        var transactionId = "txn_complete_001";
        var completeTransaction = new
        {
            id = transactionId,
            total = 15750,
            status = "approved",
            created = "2025-10-15T14:22:33Z",
            customer = new
            {
                id = "cus_test_001",
                firstname = "John",
                lastname = "Doe",
                email = "john.doe@example.com"
            },
            payment_method = new
            {
                method = "card",
                card_type = "visa",
                lastfour = "4242"
            },
            meta = new
            {
                reference = "ORDER-12345",
                tax = 1500,
                subtotal = 14250
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/transaction/{transactionId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(completeTransaction)));

        // Act
        var result = await _tool.GetTransactionAsync(transactionId);

        // Assert - Verify all key fields are present by parsing JSON
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("id").GetString().Should().Be("txn_complete_001");
        json.RootElement.GetProperty("total").GetInt32().Should().Be(15750);
        json.RootElement.GetProperty("status").GetString().Should().Be("approved");
        json.RootElement.GetProperty("customer").GetProperty("id").GetString().Should().Be("cus_test_001");
        json.RootElement.GetProperty("customer").GetProperty("firstname").GetString().Should().Be("John");
        json.RootElement.GetProperty("payment_method").GetProperty("method").GetString().Should().Be("card");
        json.RootElement.GetProperty("payment_method").GetProperty("card_type").GetString().Should().Be("visa");
        json.RootElement.GetProperty("meta").GetProperty("reference").GetString().Should().Be("ORDER-12345");
    }

    #endregion

    #region Cache Behavior Tests

    [Fact]
    public async Task GetTransactionAsync_AfterSuccessfulFetch_CachesResult()
    {
        // Arrange
        var transactionId = "txn_cache_test_001";
        var transaction = new
        {
            id = transactionId,
            total = 2500,
            status = "APPROVED"
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/transaction/{transactionId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(transaction)));

        // Act - First call
        var result1 = await _tool.GetTransactionAsync(transactionId);

        // Assert - Verify cached
        var cacheKey = $"transaction:{transactionId}";
        var cachedData = await _cache.GetStringAsync(cacheKey);
        cachedData.Should().NotBeNullOrEmpty();
        cachedData.Should().Contain(transactionId);

        // Act - Second call (should use cache)
        _fixture.Server.ResetLogEntries();
        var result2 = await _tool.GetTransactionAsync(transactionId);

        // Assert - Should not call API second time
        _fixture.Server.LogEntries.Should().BeEmpty();
        result2.Should().Be(result1);
    }

    #endregion

    public void Dispose()
    {
        _fixture.Server.Reset();
        GC.SuppressFinalize(this);
    }
}
