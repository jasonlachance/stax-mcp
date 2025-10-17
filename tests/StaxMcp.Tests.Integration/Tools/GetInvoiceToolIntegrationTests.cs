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
/// Integration tests for GetInvoiceTool using WireMock to simulate Stax API.
/// Tests real HTTP communication, response parsing, and error handling.
/// </summary>
public sealed class GetInvoiceToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly GetInvoiceTool _tool;
    private readonly ILogger<GetInvoiceTool> _logger;

    public GetInvoiceToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;
        _cache = TestHelpers.CreateTestCache();

        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        _logger = loggerFactory.CreateLogger<GetInvoiceTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);
        _tool = new GetInvoiceTool(_apiClient, _cache, _logger);
    }

    #region Successful Response Tests

    [Fact]
    public async Task GetInvoiceAsync_WithValidId_ReturnsInvoiceFromApi()
    {
        // Arrange
        var invoiceId = "inv_integration_test_001";
        var expectedResponse = new
        {
            id = invoiceId,
            customer_id = "cus_test_001",
            total = 25000,
            subtotal = 22500,
            tax = 2250,
            discount = 0,
            status = "paid",
            created = "2025-10-01T09:00:00Z",
            due_date = "2025-10-31T23:59:59Z",
            paid_at = "2025-10-10T11:15:00Z",
            memo = "Invoice for October services",
            url = "https://invoice.stax.example/inv_integration_test_001",
            items = new[]
            {
                new
                {
                    id = "item_001",
                    description = "Professional Services",
                    quantity = 10,
                    unit_price = 2250,
                    total = 22500
                }
            },
            customer = new
            {
                id = "cus_test_001",
                firstname = "John",
                lastname = "Doe",
                email = "john@example.com"
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/invoice/{invoiceId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        result.Should().NotBeNullOrEmpty();
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("id").GetString().Should().Be(invoiceId);
        json.RootElement.GetProperty("total").GetInt32().Should().Be(25000);
        json.RootElement.GetProperty("status").GetString().Should().Be("paid");
        json.RootElement.GetProperty("customer").GetProperty("email").GetString().Should().Be("john@example.com");
    }

    [Fact]
    public async Task GetInvoiceAsync_WithCachedData_DoesNotCallApi()
    {
        // Arrange
        var invoiceId = "inv_cached_001";
        var cachedInvoice = new
        {
            id = invoiceId,
            total = 15000,
            status = "sent"
        };

        var cacheKey = $"invoice:{invoiceId}";
        await _cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(cachedInvoice));

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/invoice/{invoiceId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        result.Should().Contain(invoiceId);
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("total").GetInt32().Should().Be(15000);
        _fixture.Server.LogEntries.Should().BeEmpty();
    }

    #endregion

    #region Error Response Tests

    [Fact]
    public async Task GetInvoiceAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var invoiceId = "inv_not_found";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/invoice/{invoiceId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(404)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    error = "Invoice not found",
                    code = "NOT_FOUND"
                })));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        result.Should().Contain("NOT_FOUND");
        result.Should().Contain("Invoice not found");
    }

    [Fact]
    public async Task GetInvoiceAsync_WhenServerError_ReturnsInternalError()
    {
        // Arrange
        var invoiceId = "inv_server_error";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/invoice/{invoiceId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    error = "Internal server error"
                })));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        result.Should().Contain("INTERNAL_ERROR");
    }

    #endregion

    #region Complex Invoice Data Tests

    [Fact]
    public async Task GetInvoiceAsync_WithMultipleLineItems_ParsesAllItems()
    {
        // Arrange
        var invoiceId = "inv_multi_items_001";
        var invoiceWithMultipleItems = new
        {
            id = invoiceId,
            customer_id = "cus_test_002",
            total = 50000,
            subtotal = 45000,
            tax = 4500,
            discount = 0,
            status = "viewed",
            items = new[]
            {
                new
                {
                    id = "item_001",
                    description = "Web Development - Frontend",
                    quantity = 80,
                    unit_price = 150,
                    total = 12000
                },
                new
                {
                    id = "item_002",
                    description = "Web Development - Backend",
                    quantity = 120,
                    unit_price = 175,
                    total = 21000
                },
                new
                {
                    id = "item_003",
                    description = "UI/UX Design",
                    quantity = 40,
                    unit_price = 200,
                    total = 8000
                },
                new
                {
                    id = "item_004",
                    description = "Project Management",
                    quantity = 20,
                    unit_price = 200,
                    total = 4000
                }
            },
            customer = new
            {
                id = "cus_test_002",
                company = "Startup Inc",
                email = "billing@startup.com"
            }
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/invoice/{invoiceId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(invoiceWithMultipleItems)));

        // Act
        var result = await _tool.GetInvoiceAsync(invoiceId);

        // Assert
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("id").GetString().Should().Be("inv_multi_items_001");
        json.RootElement.GetProperty("total").GetInt32().Should().Be(50000);
        json.RootElement.GetProperty("items").GetArrayLength().Should().Be(4);

        var firstItem = json.RootElement.GetProperty("items")[0];
        firstItem.GetProperty("description").GetString().Should().Be("Web Development - Frontend");
        firstItem.GetProperty("total").GetInt32().Should().Be(12000);
    }

    [Fact]
    public async Task GetInvoiceAsync_WithAllInvoiceStatuses_HandlesCorrectly()
    {
        // Test each invoice status
        var statuses = new[] { "draft", "sent", "viewed", "paid", "partially_applied", "attempted" };

        foreach (var status in statuses)
        {
            // Arrange
            var invoiceId = $"inv_status_{status}";
            var invoice = new
            {
                id = invoiceId,
                customer_id = "cus_test_001",
                total = 10000,
                status = status
            };

            _fixture.Server
                .Given(Request.Create()
                    .WithPath($"/invoice/{invoiceId}")
                    .UsingGet())
                .RespondWith(Response.Create()
                    .WithStatusCode(200)
                    .WithHeader("Content-Type", "application/json")
                    .WithBody(JsonSerializer.Serialize(invoice)));

            // Act
            var result = await _tool.GetInvoiceAsync(invoiceId);

            // Assert
            var json = JsonDocument.Parse(result);
            json.RootElement.GetProperty("status").GetString().Should().Be(status);

            // Reset for next iteration
            _fixture.Server.Reset();
        }
    }

    #endregion

    public void Dispose()
    {
        _fixture.Server.Reset();
        GC.SuppressFinalize(this);
    }
}
