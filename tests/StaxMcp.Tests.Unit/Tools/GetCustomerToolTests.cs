using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Core.Models;
using StaxMcp.Tools.Customers;
using Xunit;

namespace StaxMcp.Tests.Unit.Tools;

public class GetCustomerToolTests
{
    private readonly Mock<IStaxApiClient> _mockStaxApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetCustomerTool>> _mockLogger;
    private readonly GetCustomerTool _tool;

    public GetCustomerToolTests()
    {
        _mockStaxApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetCustomerTool>>();

        _tool = new GetCustomerTool(
            _mockStaxApiClient.Object,
            _mockCache.Object,
            _mockLogger.Object);
    }

    [Fact]
    public async Task GetCustomerAsync_WithValidId_ReturnsCustomerData()
    {
        // Arrange
        var customerId = "cust_test_12345";
        var expectedCustomer = new Customer
        {
            Id = customerId,
            FirstName = "John",
            LastName = "Doe",
            Email = "john.doe@example.com",
            Company = "Test Corp",
            Phone = "+1-555-123-4567",
            Created = DateTime.UtcNow.ToString("o"),
            Updated = DateTime.UtcNow.ToString("o"),
            Address = new CustomerAddress
            {
                Street1 = "123 Main St",
                Street2 = "Suite 100",
                City = "San Francisco",
                State = "CA",
                Zip = "94105",
                Country = "US"
            },
            Meta = new CustomerMetadata
            {
                Reference = "REF-12345",
                Notes = "VIP customer"
            }
        };

        // Mock cache miss (returns null)
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API success
        _mockStaxApiClient.Setup(x => x.GetAsync<Customer>(
                $"/customer/{customerId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedCustomer);

        // Mock cache set
        _mockCache.Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        Assert.Contains(customerId, result);
        Assert.Contains("John", result);
        Assert.Contains("Doe", result);
        Assert.Contains("john.doe@example.com", result);
        Assert.Contains("Test Corp", result);

        var customer = JsonSerializer.Deserialize<Customer>(result);
        Assert.NotNull(customer);
        Assert.Equal(customerId, customer.Id);
        Assert.Equal("John", customer.FirstName);
        Assert.Equal("Doe", customer.LastName);
        Assert.Equal("john.doe@example.com", customer.Email);
        Assert.Equal("Test Corp", customer.Company);
        Assert.NotNull(customer.Address);
        Assert.Equal("123 Main St", customer.Address.Street1);
        Assert.Equal("San Francisco", customer.Address.City);

        // Verify cache was set
        _mockCache.Verify(x => x.SetAsync(
            $"customer:{customerId}",
            It.IsAny<byte[]>(),
            It.IsAny<DistributedCacheEntryOptions>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetCustomerAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var customerId = "cust_cached_12345";
        var cachedCustomer = new Customer
        {
            Id = customerId,
            FirstName = "Jane",
            LastName = "Smith",
            Email = "jane.smith@example.com",
            Company = "Cached Corp",
            Phone = "+1-555-987-6543",
            Created = DateTime.UtcNow.ToString("o")
        };
        var cachedJson = JsonSerializer.Serialize(cachedCustomer);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        // Mock cache hit
        _mockCache.Setup(x => x.GetAsync(
                $"customer:{customerId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        Assert.Contains(customerId, result);
        Assert.Contains("Jane", result);
        Assert.Contains("Smith", result);
        Assert.Contains("jane.smith@example.com", result);
        Assert.Contains("Cached Corp", result);

        // Verify API was not called
        _mockStaxApiClient.Verify(x => x.GetAsync<Customer>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetCustomerAsync_WithEmptyId_ReturnsValidationError()
    {
        // Act
        var result = await _tool.GetCustomerAsync("", CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);

        // Verify cache and API were never called
        _mockCache.Verify(x => x.GetAsync(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);

        _mockStaxApiClient.Verify(x => x.GetAsync<Customer>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetCustomerAsync_WithWhitespaceId_ReturnsValidationError()
    {
        // Act
        var result = await _tool.GetCustomerAsync("   ", CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var customerId = "cust_not_found";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws KeyNotFoundException
        _mockStaxApiClient.Setup(x => x.GetAsync<Customer>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException($"Customer {customerId} not found"));

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("NOT_FOUND", result);
        Assert.Contains(customerId, result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var customerId = "cust_unauthorized";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws UnauthorizedAccessException
        _mockStaxApiClient.Setup(x => x.GetAsync<Customer>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("UNAUTHORIZED", result);
        Assert.Contains("Authentication failed", result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        var customerId = "cust_ratelimited";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws InvalidOperationException with rate limit message
        _mockStaxApiClient.Setup(x => x.GetAsync<Customer>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("RATE_LIMIT_EXCEEDED", result);
        Assert.Contains("try again later", result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenApiReturnsNull_ReturnsNotFoundError()
    {
        // Arrange
        var customerId = "cust_returns_null";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API returns null (customer not found)
        _mockStaxApiClient.Setup(x => x.GetAsync<Customer?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Customer?)null);

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("NOT_FOUND", result);
        Assert.Contains(customerId, result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenUnexpectedError_ReturnsInternalError()
    {
        // Arrange
        var customerId = "cust_unexpected_error";

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API throws unexpected exception
        _mockStaxApiClient.Setup(x => x.GetAsync<Customer>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Database connection failed"));

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INTERNAL_ERROR", result);
        Assert.Contains("Database connection failed", result);
    }

    [Fact]
    public async Task GetCustomerAsync_WithCompleteAddress_ReturnsAllAddressFields()
    {
        // Arrange
        var customerId = "cust_complete_address";
        var expectedCustomer = new Customer
        {
            Id = customerId,
            FirstName = "Alice",
            LastName = "Johnson",
            Email = "alice.johnson@example.com",
            Created = DateTime.UtcNow.ToString("o"),
            Address = new CustomerAddress
            {
                Street1 = "456 Oak Avenue",
                Street2 = "Apartment 3B",
                City = "Portland",
                State = "OR",
                Zip = "97201",
                Country = "US"
            }
        };

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API success
        _mockStaxApiClient.Setup(x => x.GetAsync<Customer>(
                $"/customer/{customerId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedCustomer);

        // Mock cache set
        _mockCache.Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        var customer = JsonSerializer.Deserialize<Customer>(result);
        Assert.NotNull(customer);
        Assert.NotNull(customer.Address);
        Assert.Equal("456 Oak Avenue", customer.Address.Street1);
        Assert.Equal("Apartment 3B", customer.Address.Street2);
        Assert.Equal("Portland", customer.Address.City);
        Assert.Equal("OR", customer.Address.State);
        Assert.Equal("97201", customer.Address.Zip);
        Assert.Equal("US", customer.Address.Country);
    }

    [Fact]
    public async Task GetCustomerAsync_WithNullAddress_HandlesGracefully()
    {
        // Arrange
        var customerId = "cust_no_address";
        var expectedCustomer = new Customer
        {
            Id = customerId,
            FirstName = "Bob",
            LastName = "Williams",
            Email = "bob.williams@example.com",
            Created = DateTime.UtcNow.ToString("o"),
            Address = null
        };

        // Mock cache miss
        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        // Mock API success
        _mockStaxApiClient.Setup(x => x.GetAsync<Customer>(
                $"/customer/{customerId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedCustomer);

        // Mock cache set
        _mockCache.Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _tool.GetCustomerAsync(customerId, CancellationToken.None);

        // Assert
        var customer = JsonSerializer.Deserialize<Customer>(result);
        Assert.NotNull(customer);
        Assert.Equal(customerId, customer.Id);
        Assert.Equal("Bob", customer.FirstName);
        Assert.Null(customer.Address);
    }
}
