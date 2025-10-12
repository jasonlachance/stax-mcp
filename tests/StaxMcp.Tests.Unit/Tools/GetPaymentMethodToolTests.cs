using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.PaymentMethods;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class GetPaymentMethodToolTests
{
    private readonly Mock<IStaxApiClient> _mockStaxApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetPaymentMethodTool>> _mockLogger;
    private readonly GetPaymentMethodTool _tool;

    public GetPaymentMethodToolTests()
    {
        _mockStaxApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetPaymentMethodTool>>();
        _tool = new GetPaymentMethodTool(_mockStaxApiClient.Object, _mockCache.Object, _mockLogger.Object);
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithValidPaymentMethodId_ReturnsPaymentMethodDetails()
    {
        // Arrange
        const string paymentMethodId = "pm_abc123";
        var expectedPaymentMethod = new PaymentMethod
        {
            Id = paymentMethodId,
            CustomerId = "cust_xyz789",
            Method = "card",
            PersonName = "John Doe",
            CardType = "visa",
            LastFour = "4242",
            CardExpMonth = "12",
            CardExpYear = "2025",
            IsDefault = true,
            Created = "2024-01-15T10:30:00Z",
            Address = new PaymentMethodAddress
            {
                Street1 = "123 Main St",
                City = "Seattle",
                State = "WA",
                Zip = "98101",
                Country = "US"
            }
        };

        _mockCache.Setup(x => x.GetAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<PaymentMethod>(
                $"/payment-method/{paymentMethodId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedPaymentMethod);

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        var actualPaymentMethod = JsonSerializer.Deserialize<PaymentMethod>(result);
        Assert.NotNull(actualPaymentMethod);
        Assert.Equal(paymentMethodId, actualPaymentMethod.Id);
        Assert.Equal("cust_xyz789", actualPaymentMethod.CustomerId);
        Assert.Equal("card", actualPaymentMethod.Method);
        Assert.Equal("John Doe", actualPaymentMethod.PersonName);
        Assert.Equal("visa", actualPaymentMethod.CardType);
        Assert.Equal("4242", actualPaymentMethod.LastFour);
        Assert.True(actualPaymentMethod.IsDefault);
        Assert.NotNull(actualPaymentMethod.Address);
        Assert.Equal("Seattle", actualPaymentMethod.Address.City);
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithCachedData_ReturnsCachedPaymentMethod()
    {
        // Arrange
        const string paymentMethodId = "pm_cached123";
        var cachedPaymentMethod = new PaymentMethod
        {
            Id = paymentMethodId,
            Method = "bank_account",
            BankName = "Chase Bank",
            BankType = "checking",
            Created = "2024-01-10T08:00:00Z"
        };
        var cachedJson = JsonSerializer.Serialize(cachedPaymentMethod);
        var cachedBytes = System.Text.Encoding.UTF8.GetBytes(cachedJson);

        _mockCache.Setup(x => x.GetAsync(
                $"payment-method:{paymentMethodId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        var actualPaymentMethod = JsonSerializer.Deserialize<PaymentMethod>(result);
        Assert.NotNull(actualPaymentMethod);
        Assert.Equal(paymentMethodId, actualPaymentMethod.Id);
        Assert.Equal("bank_account", actualPaymentMethod.Method);
        Assert.Equal("Chase Bank", actualPaymentMethod.BankName);

        // Verify API was not called
        _mockStaxApiClient.Verify(
            x => x.GetAsync<PaymentMethod>(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithCompleteAddress_ReturnsAllAddressFields()
    {
        // Arrange
        const string paymentMethodId = "pm_addr123";
        var paymentMethod = new PaymentMethod
        {
            Id = paymentMethodId,
            Method = "card",
            Created = "2024-01-15T10:30:00Z",
            Address = new PaymentMethodAddress
            {
                Street1 = "456 Oak Avenue",
                Street2 = "Apt 12B",
                City = "Portland",
                State = "OR",
                Zip = "97201",
                Country = "US"
            }
        };

        _mockCache.Setup(x => x.GetAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<PaymentMethod>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(paymentMethod);

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        var actualPaymentMethod = JsonSerializer.Deserialize<PaymentMethod>(result);
        Assert.NotNull(actualPaymentMethod?.Address);
        Assert.Equal("456 Oak Avenue", actualPaymentMethod.Address.Street1);
        Assert.Equal("Apt 12B", actualPaymentMethod.Address.Street2);
        Assert.Equal("Portland", actualPaymentMethod.Address.City);
        Assert.Equal("OR", actualPaymentMethod.Address.State);
        Assert.Equal("97201", actualPaymentMethod.Address.Zip);
        Assert.Equal("US", actualPaymentMethod.Address.Country);
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithEmptyPaymentMethodId_ReturnsInvalidInputError()
    {
        // Act
        var result = await _tool.GetPaymentMethodAsync(string.Empty);

        // Assert
        var errorResponse = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result);
        Assert.NotNull(errorResponse);
        Assert.True(errorResponse.ContainsKey("error"));
        Assert.Equal("INVALID_INPUT", errorResponse["error"].GetString());
        Assert.Contains("cannot be empty", errorResponse["message"].GetString());
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithWhitespacePaymentMethodId_ReturnsInvalidInputError()
    {
        // Act
        var result = await _tool.GetPaymentMethodAsync("   ");

        // Assert
        var errorResponse = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result);
        Assert.NotNull(errorResponse);
        Assert.True(errorResponse.ContainsKey("error"));
        Assert.Equal("INVALID_INPUT", errorResponse["error"].GetString());
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenPaymentMethodNotFound_ReturnsNotFoundError()
    {
        // Arrange
        const string paymentMethodId = "pm_nonexistent";

        _mockCache.Setup(x => x.GetAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<PaymentMethod>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException($"Payment method not found: {paymentMethodId}"));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        var errorResponse = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result);
        Assert.NotNull(errorResponse);
        Assert.Equal("NOT_FOUND", errorResponse["error"].GetString());
        Assert.Contains(paymentMethodId, errorResponse["payment_method_id"].GetString());
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenUnauthorized_ReturnsUnauthorizedError()
    {
        // Arrange
        const string paymentMethodId = "pm_unauthorized";

        _mockCache.Setup(x => x.GetAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<PaymentMethod>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        var errorResponse = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result);
        Assert.NotNull(errorResponse);
        Assert.Equal("UNAUTHORIZED", errorResponse["error"].GetString());
        Assert.Contains("credentials", errorResponse["message"].GetString());
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenRateLimitExceeded_ReturnsRateLimitError()
    {
        // Arrange
        const string paymentMethodId = "pm_ratelimit";

        _mockCache.Setup(x => x.GetAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<PaymentMethod>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("429 Too Many Requests"));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        var errorResponse = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result);
        Assert.NotNull(errorResponse);
        Assert.Equal("RATE_LIMIT_EXCEEDED", errorResponse["error"].GetString());
        Assert.Contains("rate limit", errorResponse["message"].GetString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenApiReturnsNull_ReturnsNotFoundError()
    {
        // Arrange
        const string paymentMethodId = "pm_null";

        _mockCache.Setup(x => x.GetAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentMethod?)null);

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        var errorResponse = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result);
        Assert.NotNull(errorResponse);
        Assert.Equal("NOT_FOUND", errorResponse["error"].GetString());
        Assert.Contains(paymentMethodId, errorResponse["payment_method_id"].GetString());
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenUnexpectedError_ReturnsInternalError()
    {
        // Arrange
        const string paymentMethodId = "pm_error";

        _mockCache.Setup(x => x.GetAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockStaxApiClient.Setup(x => x.GetAsync<PaymentMethod>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Something went wrong"));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        var errorResponse = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result);
        Assert.NotNull(errorResponse);
        Assert.Equal("INTERNAL_ERROR", errorResponse["error"].GetString());
        Assert.Contains("unexpected error", errorResponse["message"].GetString(), StringComparison.OrdinalIgnoreCase);
    }
}
