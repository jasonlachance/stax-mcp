using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Customers;
using System.Text;
using System.Text.Json;
using Xunit;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class GetCustomerToolTests
{
    private readonly Mock<IStaxApiClient> _mockApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetCustomerTool>> _mockLogger;
    private readonly GetCustomerTool _tool;

    public GetCustomerToolTests()
    {
        _mockApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetCustomerTool>>();
        _tool = new GetCustomerTool(_mockApiClient.Object, _mockCache.Object, _mockLogger.Object);
    }

    #region Happy Path Tests

    [Fact]
    public async Task GetCustomerAsync_WithValidId_ReturnsCustomer()
    {
        // Arrange
        var customerId = "cus_test123";
        var customer = CreateSampleCustomer(customerId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Customer?>(
                $"/customer/{customerId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        Assert.NotNull(result);
        var deserializedResult = JsonSerializer.Deserialize<Customer>(result);
        Assert.NotNull(deserializedResult);
        Assert.Equal(customerId, deserializedResult.Id);
        Assert.Equal("john.doe@example.com", deserializedResult.Email);
    }

    [Fact]
    public async Task GetCustomerAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var customerId = "cus_cached123";
        var customer = CreateSampleCustomer(customerId);
        var cachedJson = JsonSerializer.Serialize(customer);
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        Assert.NotNull(result);
        Assert.Contains(customerId, result);

        // Verify API was NOT called
        _mockApiClient.Verify(x => x.GetAsync<Customer?>(
            It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetCustomerAsync_AfterFetching_CachesResult()
    {
        // Arrange
        var customerId = "cus_cache_test";
        var customer = CreateSampleCustomer(customerId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Customer?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);

        // Act
        await _tool.GetCustomerAsync(customerId);

        // Assert
        _mockCache.Verify(x => x.SetAsync(
            It.IsAny<string>(),
            It.IsAny<byte[]>(),
            It.IsAny<DistributedCacheEntryOptions>(),
            default), Times.Once);
    }

    #endregion

    #region Validation Tests

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetCustomerAsync_WithInvalidId_ReturnsError(string? customerId)
    {
        // Act
        var result = await _tool.GetCustomerAsync(customerId!);

        // Assert
        Assert.Contains("error", result);
        Assert.Contains("INVALID_INPUT", result);
    }

    #endregion

    #region Error Handling Tests

    [Fact]
    public async Task GetCustomerAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var customerId = "cus_notfound";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Customer?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Customer?)null);

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        Assert.Contains("NOT_FOUND", result);
        Assert.Contains(customerId, result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var customerId = "cus_auth_fail";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Customer?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        Assert.Contains("UNAUTHORIZED", result);
        Assert.Contains("Authentication failed", result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        var customerId = "cus_rate_limit";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Customer?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Rate limit exceeded"));

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        Assert.Contains("RATE_LIMIT_EXCEEDED", result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenApiThrowsException_ReturnsInternalError()
    {
        // Arrange
        var customerId = "cus_error";

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient.Setup(x => x.GetAsync<Customer?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Network error"));

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        Assert.Contains("INTERNAL_ERROR", result);
        Assert.Contains("Network error", result);
    }

    [Fact]
    public async Task GetCustomerAsync_WhenCacheThrows_StillFetchesFromApi()
    {
        // Arrange
        var customerId = "cus_cache_fail";
        var customer = CreateSampleCustomer(customerId);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), default))
            .ThrowsAsync(new InvalidOperationException("Cache unavailable"));

        _mockApiClient.Setup(x => x.GetAsync<Customer?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);

        // Act
        var result = await _tool.GetCustomerAsync(customerId);

        // Assert
        Assert.NotNull(result);
        Assert.Contains(customerId, result);
    }

    #endregion

    #region Helper Methods

    private static Customer CreateSampleCustomer(string id)
    {
        return new Customer
        {
            Id = id,
            Email = "john.doe@example.com",
            FirstName = "John",
            LastName = "Doe",
            Company = "Test Company",
            Phone = "555-1234",
            Address = new CustomerAddress
            {
                Street1 = "123 Main St",
                City = "Test City",
                State = "CA",
                Zip = "12345",
                Country = "US"
            }
        };
    }

    #endregion
}
