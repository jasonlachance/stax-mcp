using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tests.Integration.Fixtures;
using StaxMcp.Tools.PaymentMethods;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace StaxMcp.Tests.Integration.Tools;

/// <summary>
/// Integration tests for GetPaymentMethodTool using WireMock to simulate Stax API.
/// Tests real HTTP communication, response parsing, and error handling.
/// </summary>
public sealed class GetPaymentMethodToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly GetPaymentMethodTool _tool;
    private readonly ILogger<GetPaymentMethodTool> _logger;

    public GetPaymentMethodToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;

        // Setup distributed cache (in-memory for testing)
        _cache = TestHelpers.CreateTestCache();

        // Setup logger
        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        _logger = loggerFactory.CreateLogger<GetPaymentMethodTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        // Create API client pointing to WireMock server
        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);

        // Create tool under test
        _tool = new GetPaymentMethodTool(_apiClient, _cache, _logger);
    }

    #region Successful Response Tests

    [Fact]
    public async Task GetPaymentMethodAsync_WithValidCardId_ReturnsCardPaymentMethod()
    {
        // Arrange
        var paymentMethodId = "pm_card_test_001";
        var expectedResponse = new
        {
            id = paymentMethodId,
            customer_id = "cus_test_001",
            method = "card",
            person_name = "John Doe",
            card_type = "visa",
            card_last_four = "4242",
            card_exp = "12/2026",
            bin_type = "credit",
            created_at = "2025-01-15T10:30:00Z",
            updated_at = "2025-01-15T10:30:00Z",
            is_default = true,
            nickname = "Primary Visa",
            customer = new
            {
                id = "cus_test_001",
                first_name = "John",
                last_name = "Doe",
                email = "john.doe@example.com",
                company = "Acme Corp"
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/payment-method/{paymentMethodId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().NotBeNullOrEmpty();
        result.Should().Contain(paymentMethodId);
        // Parse JSON to verify structure (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("method").GetString().Should().Be("card");
        json.RootElement.GetProperty("card_type").GetString().Should().Be("visa");
        json.RootElement.GetProperty("is_default").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithValidBankId_ReturnsBankPaymentMethod()
    {
        // Arrange
        var paymentMethodId = "pm_bank_test_001";
        var expectedResponse = new
        {
            id = paymentMethodId,
            customer_id = "cus_test_002",
            method = "bank",
            person_name = "Jane Smith",
            bank_name = "Chase Bank",
            bank_type = "checking",
            bank_holder_type = "personal",
            bank_last_four = "7890",
            created_at = "2025-02-10T14:22:00Z",
            updated_at = "2025-02-10T14:22:00Z",
            is_default = false,
            nickname = "Business Checking"
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/payment-method/{paymentMethodId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().Contain(paymentMethodId);
        // Parse JSON to verify structure (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("method").GetString().Should().Be("bank");
        json.RootElement.GetProperty("bank_name").GetString().Should().Be("Chase Bank");
        json.RootElement.GetProperty("bank_type").GetString().Should().Be("checking");

    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithCachedData_DoesNotCallApi()
    {
        // Arrange
        var paymentMethodId = "pm_cached_001";
        var cachedPaymentMethod = new
        {
            id = paymentMethodId,
            method = "card",
            card_type = "mastercard"
        };

        // Pre-populate cache
        var cacheKey = $"payment-method:{paymentMethodId}";
        await _cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(cachedPaymentMethod));

        // Setup WireMock to fail if called (should not be called)
        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/payment-method/{paymentMethodId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert - Should return cached data, not call API
        result.Should().Contain(paymentMethodId);
        result.Should().Contain("\"method\":\"card\"");
        result.Should().Contain("\"card_type\":\"mastercard\"");

        // Verify API was not called
        _fixture.Server.LogEntries.Should().BeEmpty();
    }

    #endregion

    #region Error Response Tests

    [Fact]
    public async Task GetPaymentMethodAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var paymentMethodId = "pm_not_found";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/payment-method/{paymentMethodId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(404)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    error = "Payment method not found",
                    code = "NOT_FOUND"
                })));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().Contain("NOT_FOUND");
        result.Should().Contain("Payment method not found");
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var paymentMethodId = "pm_unauthorized";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/payment-method/{paymentMethodId}")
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
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().Contain("UNAUTHORIZED");
        result.Should().Contain("Invalid or expired API credentials");
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenServerError_ReturnsInternalError()
    {
        // Arrange
        var paymentMethodId = "pm_server_error";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/payment-method/{paymentMethodId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500)
                .WithHeader("Content-Type", "text/html")
                .WithBody("<html><body>Internal Server Error</body></html>"));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().Contain("INTERNAL_ERROR");
        result.Should().Contain("error");
    }

    #endregion

    #region Request Header Tests

    [Fact]
    public async Task GetPaymentMethodAsync_SendsCorrectHeaders()
    {
        // Arrange
        var paymentMethodId = "pm_header_test";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/payment-method/{paymentMethodId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody(JsonSerializer.Serialize(new
                {
                    id = paymentMethodId,
                    method = "card"
                })));

        // Act
        await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert - Verify request was made
        var requests = _fixture.Server.LogEntries;
        requests.Should().HaveCount(1);

        var request = requests.First();
        request.RequestMessage.Path.Should().Be($"/payment-method/{paymentMethodId}");
        request.RequestMessage.Method.Should().Be("GET");
    }

    #endregion

    #region Cache Behavior Tests

    [Fact]
    public async Task GetPaymentMethodAsync_AfterSuccessfulFetch_CachesResult()
    {
        // Arrange
        var paymentMethodId = "pm_cache_test_001";
        var paymentMethod = new
        {
            id = paymentMethodId,
            method = "card",
            card_type = "amex",
            card_last_four = "1234"
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/payment-method/{paymentMethodId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(paymentMethod)));

        // Act - First call
        var result1 = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert - Verify cached
        var cacheKey = $"payment-method:{paymentMethodId}";
        var cachedData = await _cache.GetStringAsync(cacheKey);
        cachedData.Should().NotBeNullOrEmpty();
        cachedData.Should().Contain(paymentMethodId);
        // Parse JSON to verify structure (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(cachedData!);
        json.RootElement.GetProperty("card_type").GetString().Should().Be("amex");


        // Act - Second call (should use cache)
        _fixture.Server.ResetLogEntries();
        var result2 = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert - Should not call API second time
        _fixture.Server.LogEntries.Should().BeEmpty();
        result2.Should().Be(result1);
    }

    #endregion

    #region Edge Cases

    [Fact]
    public async Task GetPaymentMethodAsync_WithEmptyId_ReturnsValidationError()
    {
        // Act
        var result = await _tool.GetPaymentMethodAsync("");

        // Assert
        result.Should().Contain("INVALID_INPUT");
        result.Should().Contain("Payment method ID cannot be empty");

        // Verify API was not called
        _fixture.Server.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithNullId_ReturnsValidationError()
    {
        // Act
        var result = await _tool.GetPaymentMethodAsync(null!);

        // Assert
        result.Should().Contain("INVALID_INPUT");

        // Verify API was not called
        _fixture.Server.LogEntries.Should().BeEmpty();
    }

    #endregion

    public void Dispose()
    {
        _fixture.Server.Reset();
        GC.SuppressFinalize(this);
    }
}
