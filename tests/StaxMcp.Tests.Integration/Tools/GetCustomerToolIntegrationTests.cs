using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tests.Integration.Fixtures;
using StaxMcp.Tools.Customers;
using System.Text.Json;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace StaxMcp.Tests.Integration.Tools;

/// <summary>
/// Integration tests for GetCustomerTool using WireMock to simulate Stax API.
/// Tests real HTTP communication, response parsing, and error handling.
/// </summary>
public sealed class GetCustomerToolIntegrationTests : IClassFixture<WireMockServerFixture>, IDisposable
{
    private readonly WireMockServerFixture _fixture;
    private readonly IStaxApiClient _apiClient;
    private readonly IDistributedCache _cache;
    private readonly GetCustomerTool _tool;
    private readonly ILogger<GetCustomerTool> _logger;

    public GetCustomerToolIntegrationTests(WireMockServerFixture fixture)
    {
        _fixture = fixture;
        _cache = TestHelpers.CreateTestCache();

        var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        _logger = loggerFactory.CreateLogger<GetCustomerTool>();
        var apiLogger = loggerFactory.CreateLogger<StaxApiClient>();

        _apiClient = TestHelpers.CreateTestApiClient(_fixture, apiLogger);
        _tool = new GetCustomerTool(_apiClient, _cache, _logger);
    }

    #region Successful Response Tests

    [Fact]
    public async Task GetCustomerAsync_WithValidId_ReturnsCustomerFromApi()
    {
        // Arrange
        var customerId = "cus_integration_test_001";
        var expectedResponse = new
        {
            id = customerId,
            firstname = "John",
            lastname = "Doe",
            company = "Acme Corp",
            email = "john.doe@acme.com",
            phone = "+1-555-0100",
            address = new
            {
                street1 = "123 Main St",
                city = "San Francisco",
                state = "CA",
                zip = "94105",
                country = "USA"
            },
            created = "2025-01-15T10:00:00Z",
            updated = "2025-10-15T14:30:00Z"
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/customer/{customerId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(expectedResponse)));

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        result.Should().NotBeNullOrEmpty();
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("id").GetString().Should().Be(customerId);
        json.RootElement.GetProperty("firstname").GetString().Should().Be("John");
        json.RootElement.GetProperty("lastname").GetString().Should().Be("Doe");
        json.RootElement.GetProperty("email").GetString().Should().Be("john.doe@acme.com");
    }

    [Fact]
    public async Task GetCustomerAsync_WithCachedData_DoesNotCallApi()
    {
        // Arrange
        var customerId = "cus_cached_001";
        var cachedCustomer = new
        {
            id = customerId,
            firstname = "Jane",
            lastname = "Smith",
            email = "jane@example.com"
        };

        var cacheKey = $"customer:{customerId}";
        await _cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(cachedCustomer));

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/customer/{customerId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(500));

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        result.Should().Contain(customerId);
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("firstname").GetString().Should().Be("Jane");
        _fixture.Server.LogEntries.Should().BeEmpty();
    }

    #endregion

    #region Error Response Tests

    [Fact]
    public async Task GetCustomerAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var customerId = "cus_not_found";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/customer/{customerId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(404)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(new
                {
                    error = "Customer not found",
                    code = "NOT_FOUND"
                })));

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        result.Should().Contain("NOT_FOUND");
        result.Should().Contain("Customer not found");
    }

    [Fact]
    public async Task GetCustomerAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var customerId = "cus_unauthorized";

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/customer/{customerId}")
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
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        result.Should().Contain("UNAUTHORIZED");
        result.Should().Contain("Authentication failed");
    }

    #endregion

    #region Complex Customer Data Tests

    [Fact]
    public async Task GetCustomerAsync_WithCompleteCustomerData_ParsesAllFields()
    {
        // Arrange
        var customerId = "cus_complete_001";
        var completeCustomer = new
        {
            id = customerId,
            firstname = "Emily",
            lastname = "Johnson",
            company = "Tech Innovations Inc",
            email = "emily.johnson@techinnovations.com",
            phone = "+1-555-0199",
            address = new
            {
                street1 = "456 Innovation Drive",
                street2 = "Suite 200",
                city = "Austin",
                state = "TX",
                zip = "78701",
                country = "USA"
            },
            meta = new
            {
                notes = "VIP customer - high volume",
                reference = "CRM-2025-001"
            },
            created = "2025-01-01T08:00:00Z",
            updated = "2025-10-15T16:45:00Z"
        };

        _fixture.Server
            .Given(Request.Create()
                .WithPath($"/customer/{customerId}")
                .UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody(JsonSerializer.Serialize(completeCustomer)));

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        var json = JsonDocument.Parse(result);
        json.RootElement.GetProperty("id").GetString().Should().Be("cus_complete_001");
        json.RootElement.GetProperty("company").GetString().Should().Be("Tech Innovations Inc");
        var address = json.RootElement.GetProperty("address");
        address.GetProperty("city").GetString().Should().Be("Austin");
        address.GetProperty("state").GetString().Should().Be("TX");
    }

    #endregion

    public void Dispose()
    {
        _fixture.Server.Reset();
        GC.SuppressFinalize(this);
    }
}
