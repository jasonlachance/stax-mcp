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
/// Integration tests for ListPaymentMethodsTool using WireMock to simulate Stax API.
/// Tests real HTTP communication, pagination, and response parsing.
/// </summary>
public sealed class ListPaymentMethodsToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly ListPaymentMethodsTool _tool;
    private readonly ILogger<ListPaymentMethodsTool> _logger;

    public ListPaymentMethodsToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;

        // Setup distributed cache (in-memory for testing)
        _cache = TestHelpers.CreateTestCache();

        // Setup logger
        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        _logger = loggerFactory.CreateLogger<ListPaymentMethodsTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        // Create API client pointing to WireMock server
        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);

        // Create tool under test
        _tool = new ListPaymentMethodsTool(_apiClient, _cache, _logger);
    }

    #region Pagination Tests

    [Fact]
    public async Task ListPaymentMethodsAsync_WithDefaultParams_ReturnsFirstPage()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new object[]
            {
                new
                {
                    id = "pm_001",
                    method = "card",
                    card_type = "visa",
                    card_last_four = "4242",
                    is_default = true
                },
                new
                {
                    id = "pm_002",
                    method = "card",
                    card_type = "mastercard",
                    card_last_four = "5555",
                    is_default = false
                },
                new
                {
                    id = "pm_003",
                    method = "bank",
                    bank_name = "Chase",
                    bank_last_four = "7890",
                    is_default = false
                }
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
                .WithPath("/payment-methods")
                .WithParam("page", "1")
                .WithParam("per_page", "20")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        result.Should().Contain("pm_001");
        result.Should().Contain("pm_002");
        result.Should().Contain("pm_003");
        // Parse JSON to verify structure (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("data").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithCustomPageSize_UsesSpecifiedSize()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "pm_001", method = "card", card_type = "visa" },
                new { id = "pm_002", method = "card", card_type = "mastercard" }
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
                .WithPath("/payment-methods")
                .WithParam("page", "1")
                .WithParam("per_page", "2")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListPaymentMethodsAsync(pageSize: 2);

        // Assert
        result.Should().Contain("pm_001");
        result.Should().Contain("pm_002");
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
    public async Task ListPaymentMethodsAsync_WithEmptyResult_ReturnsEmptyData()
    {
        // Arrange
        var expectedResponse = new
        {
            data = Array.Empty<object>(),
            pagination = new
            {
                page = 1,
                per_page = 100,
                total_count = 0,
                total_pages = 0
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        // Parse JSON to verify structure (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("pagination").GetProperty("total").GetInt32().Should().Be(0);
        json.RootElement.GetProperty("data").GetArrayLength().Should().Be(0);
    }

    #endregion

    #region Customer Filter Tests

    [Fact]
    public async Task ListPaymentMethodsAsync_WithCustomerId_AppliesCustomerFilter()
    {
        // Arrange
        var customerId = "cus_test_001";
        var expectedResponse = new
        {
            data = new object[]
            {
                new
                {
                    id = "pm_001",
                    customer_id = customerId,
                    method = "card",
                    card_type = "visa",
                    is_default = true
                },
                new
                {
                    id = "pm_002",
                    customer_id = customerId,
                    method = "bank",
                    bank_name = "Wells Fargo",
                    is_default = false
                }
            },
            pagination = new { page = 1, per_page = 100, total_count = 2, total_pages = 1 }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
                .WithParam("customer_id", customerId)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListPaymentMethodsAsync(customerId: customerId);

        // Assert
        result.Should().Contain("pm_001");
        result.Should().Contain("pm_002");
        result.Should().Contain(customerId);

        // Verify filter was applied
        var requests = _fixture.Server.LogEntries;
        requests.Should().HaveCount(1);
        var queryParams = requests.First().RequestMessage.Query;
        queryParams.Should().Contain(kv => kv.Key == "customer_id" && kv.Value.First() == customerId);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WithCustomerIdAndPageSize_CombinesParameters()
    {
        // Arrange
        var customerId = "cus_test_001";
        var expectedResponse = new
        {
            data = new[]
            {
                new { id = "pm_001", customer_id = customerId, method = "card" }
            },
            pagination = new { current_page = 1, per_page = 5, total = 5, total_pages = 1, has_next = false, has_previous = false }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
                .WithParam("customer_id", customerId)
                .WithParam("per_page", "5")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListPaymentMethodsAsync(customerId: customerId, pageSize: 5);

        // Assert
        result.Should().Contain("pm_001");
        // Parse JSON to verify pagination (handles WriteIndented=true formatting)
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("pagination").GetProperty("per_page").GetInt32().Should().Be(5);

        // Verify both parameters were used in query
        var requests = _fixture.Server.LogEntries;
        var queryParams = requests.First().RequestMessage.Query;
        queryParams.Should().Contain(kv => kv.Key == "customer_id" && kv.Value.First() == customerId);
        queryParams.Should().Contain(kv => kv.Key == "per_page" && kv.Value.First() == "5");
    }

    #endregion

    #region Mixed Payment Method Types Tests

    [Fact]
    public async Task ListPaymentMethodsAsync_WithMixedCardAndBankMethods_ParsesAllCorrectly()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new object[]
            {
                new
                {
                    id = "pm_card_001",
                    method = "card",
                    card_type = "visa",
                    card_last_four = "1234",
                    card_exp = "12/2025",
                    person_name = "John Doe",
                    is_default = true
                },
                new
                {
                    id = "pm_bank_001",
                    method = "bank",
                    bank_name = "Bank of America",
                    bank_type = "checking",
                    bank_last_four = "5678",
                    person_name = "Jane Smith",
                    is_default = false
                },
                new
                {
                    id = "pm_card_002",
                    method = "card",
                    card_type = "amex",
                    card_last_four = "9999",
                    is_default = false
                }
            },
            pagination = new { current_page = 1, per_page = 20, total = 3, total_pages = 1, has_next = false, has_previous = false }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
                // Assert - verify all payment methods are returned\n        result.Should().Contain(\"pm_card_001\");\n        result.Should().Contain(\"pm_bank_001\");\n        result.Should().Contain(\"pm_card_002\");\n        result.Should().Contain(\"Bank of America\");\n        // Parse JSON to verify data (handles WriteIndented=true formatting)\n        var json = JsonDocument.Parse(result);\n        json.RootElement.GetProperty(\"data\")[0].GetProperty(\"card_type\").GetString().Should().Be(\"visa\");\n        json.RootElement.GetProperty(\"data\")[2].GetProperty(\"card_type\").GetString().Should().Be(\"amex\");\n    }

    }

    #endregion

    #region Error Response Tests

    [Fact]
    public async Task ListPaymentMethodsAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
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
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        result.Should().Contain("UNAUTHORIZED");
        result.Should().Contain("Authentication failed - check API key configuration");
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_WhenServerError_ReturnsInternalError()
    {
        // Arrange
        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500)
                .WithBody("Internal Server Error"));

        // Act
        var result = await _tool.ListPaymentMethodsAsync();

        // Assert
        result.Should().Contain("INTERNAL_ERROR");
        result.Should().Contain("error");
    }

    #endregion

    #region Cache Behavior Tests

    [Fact]
    public async Task ListPaymentMethodsAsync_WithDifferentCustomers_UsesDifferentCacheKeys()
    {
        // Arrange
        var customer1Id = "cus_001";
        var customer2Id = "cus_002";

        var response1 = new
        {
            data = new[] { new { id = "pm_001", customer_id = customer1Id, method = "card" } },
            pagination = new { current_page = 1, per_page = 20, total = 1, total_pages = 1, has_next = false, has_previous = false }
        };

        var response2 = new
        {
            data = new[] { new { id = "pm_002", customer_id = customer2Id, method = "bank" } },
            pagination = new { current_page = 1, per_page = 20, total = 1, total_pages = 1, has_next = false, has_previous = false }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
                .WithParam("customer_id", customer1Id)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody(JsonSerializer.Serialize(response1)));

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
                .WithParam("customer_id", customer2Id)
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody(JsonSerializer.Serialize(response2)));

        // Act
        var result1 = await _tool.ListPaymentMethodsAsync(customerId: customer1Id);
        var result2 = await _tool.ListPaymentMethodsAsync(customerId: customer2Id);

        // Assert - Both should return different results
        result1.Should().Contain("pm_001");
        result1.Should().Contain(customer1Id);
        var json1 = JsonDocument.Parse(result1);
        json1.RootElement.GetProperty("data")[0].GetProperty("method").GetString().Should().Be("card");

        result2.Should().Contain("pm_002");
        result2.Should().Contain(customer2Id);
        var json2 = JsonDocument.Parse(result2);
        json2.RootElement.GetProperty("data")[0].GetProperty("method").GetString().Should().Be("bank");

        // Verify both API calls were made (different cache keys)
        _fixture.Server.LogEntries.Should().HaveCount(2);
    }

    [Fact]
    public async Task ListPaymentMethodsAsync_CalledTwiceWithSameParams_UsesCacheSecondTime()
    {
        // Arrange
        var expectedResponse = new
        {
            data = new[] { new { id = "pm_001", method = "card" } },
            pagination = new { page = 1, per_page = 100, total_count = 1, total_pages = 1 }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath("/payment-methods")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act - First call
        var result1 = await _tool.ListPaymentMethodsAsync();

        // Reset log entries to track second call
        _fixture.Server.ResetLogEntries();

        // Act - Second call with same parameters
        var result2 = await _tool.ListPaymentMethodsAsync();

        // Assert - Should return same data
        result1.Should().Be(result2);

        // Verify API was not called second time (cache hit)
        _fixture.Server.LogEntries.Should().BeEmpty();
    }

    #endregion

    public void Dispose()
    {
        _fixture.Server.Reset();
        GC.SuppressFinalize(this);
    }
}
