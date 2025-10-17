using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.PaymentMethods;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class GetPaymentMethodToolTests
{
    private readonly Mock<IStaxApiClient> _mockApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetPaymentMethodTool>> _mockLogger;
    private readonly GetPaymentMethodTool _tool;

    public GetPaymentMethodToolTests()
    {
        _mockApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetPaymentMethodTool>>();
        _tool = new GetPaymentMethodTool(_mockApiClient.Object, _mockCache.Object, _mockLogger.Object);
    }

    #region Happy Path Tests

    [Fact]
    public async Task GetPaymentMethodAsync_WithValidId_ReturnsPaymentMethod()
    {
        // Arrange
        var paymentMethodId = "pm_test123";
        var paymentMethod = CreateSamplePaymentMethod(paymentMethodId);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethod?>(
                $"/payment-method/{paymentMethodId}",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(paymentMethod);

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().NotBeNull();
        var deserializedResult = JsonSerializer.Deserialize<PaymentMethod>(result);
        deserializedResult.Should().NotBeNull();
        deserializedResult!.Id.Should().Be(paymentMethodId);
        deserializedResult.Method.Should().Be("credit_card");
        deserializedResult.LastFour.Should().Be("4242");
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WithCachedData_ReturnsCachedResult()
    {
        // Arrange
        var paymentMethodId = "pm_cached123";
        var paymentMethod = CreateSamplePaymentMethod(paymentMethodId);
        var cachedJson = JsonSerializer.Serialize(paymentMethod, new JsonSerializerOptions { WriteIndented = true });
        var cachedBytes = Encoding.UTF8.GetBytes(cachedJson);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedBytes);

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().NotBeNull();
        result.Should().Contain(paymentMethodId);

        var deserializedResult = JsonSerializer.Deserialize<PaymentMethod>(result);
        deserializedResult.Should().NotBeNull();
        deserializedResult!.Id.Should().Be(paymentMethodId);

        _mockApiClient.Verify(
            x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never,
            "Should not call API when cached data exists");
    }

    [Fact]
    public async Task GetPaymentMethodAsync_AfterFetching_CachesResult()
    {
        // Arrange
        var paymentMethodId = "pm_cache_test";
        var paymentMethod = CreateSamplePaymentMethod(paymentMethodId);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(paymentMethod);

        _mockCache
            .Setup(x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.IsAny<DistributedCacheEntryOptions>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        _mockCache.Verify(
            x => x.SetAsync(
                It.IsAny<string>(),
                It.IsAny<byte[]>(),
                It.Is<DistributedCacheEntryOptions>(opts =>
                    opts.AbsoluteExpirationRelativeToNow == TimeSpan.FromMinutes(10)),
                It.IsAny<CancellationToken>()),
            Times.Once,
            "Should cache successful response with 10 minute TTL");
    }

    #endregion

    #region Validation Tests

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetPaymentMethodAsync_WithInvalidId_ReturnsError(string? paymentMethodId)
    {
        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId!);

        // Assert
        result.Should().Contain("error");
        result.Should().Contain("INVALID_INPUT");
        result.Should().Contain("Payment method ID cannot be empty");
    }

    #endregion

    #region Error Handling Tests

    [Fact]
    public async Task GetPaymentMethodAsync_WhenNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var paymentMethodId = "pm_notfound";

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentMethod?)null);

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().Contain("NOT_FOUND");
        result.Should().Contain(paymentMethodId);
        result.Should().Contain("Payment method not found");
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenUnauthorized_ReturnsAuthError()
    {
        // Arrange
        var paymentMethodId = "pm_auth_fail";

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedAccessException("Invalid API key"));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().Contain("UNAUTHORIZED");
        result.Should().Contain("Invalid or expired API credentials");
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenRateLimited_ReturnsRateLimitError()
    {
        // Arrange
        var paymentMethodId = "pm_rate_limit";

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("429 Too Many Requests"));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().Contain("RATE_LIMIT_EXCEEDED");
        result.Should().Contain("API rate limit exceeded");
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenApiThrowsException_ReturnsInternalError()
    {
        // Arrange
        var paymentMethodId = "pm_error";

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[]?)null);

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Network error"));

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().Contain("INTERNAL_ERROR");
        result.Should().Contain("Network error");
        result.Should().Contain("unexpected error");
    }

    [Fact]
    public async Task GetPaymentMethodAsync_WhenCacheThrows_StillFetchesFromApi()
    {
        // Arrange
        var paymentMethodId = "pm_cache_fail";
        var paymentMethod = CreateSamplePaymentMethod(paymentMethodId);

        _mockCache
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Cache unavailable"));

        _mockApiClient
            .Setup(x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(paymentMethod);

        // Act
        var result = await _tool.GetPaymentMethodAsync(paymentMethodId);

        // Assert
        result.Should().NotBeNull();
        result.Should().Contain(paymentMethodId);

        var deserializedResult = JsonSerializer.Deserialize<PaymentMethod>(result);
        deserializedResult.Should().NotBeNull();
        deserializedResult!.Id.Should().Be(paymentMethodId);

        _mockApiClient.Verify(
            x => x.GetAsync<PaymentMethod?>(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once,
            "Should still call API when cache fails");
    }

    #endregion

    #region Helper Methods

    private static PaymentMethod CreateSamplePaymentMethod(string id) =>
        TestDataBuilder.CreateSamplePaymentMethod(id);

    #endregion
}
