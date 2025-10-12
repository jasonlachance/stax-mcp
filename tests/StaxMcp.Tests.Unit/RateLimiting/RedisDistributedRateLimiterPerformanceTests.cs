using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using StackExchange.Redis;
using StaxMcp.Infrastructure.RateLimiting;
using System.Diagnostics;

namespace StaxMcp.Tests.Unit.RateLimiting;

/// <summary>
/// Performance tests for RedisDistributedRateLimiter to ensure it handles
/// high concurrency and load correctly.
/// </summary>
public sealed class RedisDistributedRateLimiterPerformanceTests : IDisposable
{
    private readonly Mock<IConnectionMultiplexer> _mockRedis;
    private readonly Mock<IDatabase> _mockDatabase;
    private readonly Mock<ITransaction> _mockTransaction;
    private readonly Mock<ILogger<RedisDistributedRateLimiter>> _mockLogger;
    private readonly RateLimitingOptions _options;
    private readonly RedisDistributedRateLimiter _rateLimiter;

    public RedisDistributedRateLimiterPerformanceTests()
    {
        _mockRedis = new Mock<IConnectionMultiplexer>();
        _mockDatabase = new Mock<IDatabase>();
        _mockTransaction = new Mock<ITransaction>();
        _mockLogger = new Mock<ILogger<RedisDistributedRateLimiter>>();

        _options = new RateLimitingOptions
        {
            Enabled = true,
            RequestsPerMinute = 90,
            SegmentCount = 6,
            RedisKeyPrefix = "rate_limit"
        };

        // Setup mock behavior
        _mockRedis.Setup(r => r.GetDatabase(It.IsAny<int>(), It.IsAny<object>()))
            .Returns(_mockDatabase.Object);

        _mockDatabase.Setup(db => db.CreateTransaction(It.IsAny<object>()))
            .Returns(_mockTransaction.Object);

        _rateLimiter = new RedisDistributedRateLimiter(
            _mockRedis.Object,
            Options.Create(_options),
            _mockLogger.Object);
    }

    [Fact]
    public async Task RateLimiter_Should_Handle_HighConcurrency()
    {
        // Arrange
        var requestCount = 100;
        var currentCount = 0L;

        SetupMockTransaction(ref currentCount);

        // Act
        var stopwatch = Stopwatch.StartNew();
        var tasks = Enumerable.Range(0, requestCount)
            .Select(_ => _rateLimiter.CheckRateLimitAsync("test-client"));

        var results = await Task.WhenAll(tasks);
        stopwatch.Stop();

        // Assert
        results.Should().HaveCount(requestCount);
        results.Count(r => r.IsAllowed).Should().BeLessThanOrEqualTo(_options.RequestsPerMinute);
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(5000,
            "100 concurrent requests should complete within 5 seconds");
    }

    [Fact]
    public async Task RateLimiter_Should_Handle_BurstTraffic()
    {
        // Arrange
        var burstSize = 150;
        var currentCount = 0L;

        SetupMockTransaction(ref currentCount);

        // Act
        var stopwatch = Stopwatch.StartNew();
        var tasks = Enumerable.Range(0, burstSize)
            .Select(_ => _rateLimiter.CheckRateLimitAsync("burst-client"));

        var results = await Task.WhenAll(tasks);
        stopwatch.Stop();

        // Assert
        results.Should().HaveCount(burstSize);
        results.Count(r => r.IsAllowed).Should().BeLessThanOrEqualTo(_options.RequestsPerMinute);
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(3000,
            "burst of 150 requests should complete within 3 seconds");
    }

    [Fact]
    public async Task RateLimiter_Should_Maintain_Accuracy_Under_Load()
    {
        // Arrange
        var iterations = 10;
        var requestsPerIteration = 100;
        var totalAllowed = 0;
        var currentCount = 0L;

        SetupMockTransaction(ref currentCount);

        // Act
        var stopwatch = Stopwatch.StartNew();

        for (var i = 0; i < iterations; i++)
        {
            Interlocked.Exchange(ref currentCount, 0);
            var tasks = Enumerable.Range(0, requestsPerIteration)
                .Select(_ => _rateLimiter.CheckRateLimitAsync($"load-test-{i}"));

            var results = await Task.WhenAll(tasks);
            totalAllowed += results.Count(r => r.IsAllowed);
            await Task.Delay(100);
        }

        stopwatch.Stop();

        // Assert
        var averageAllowedPerIteration = (double)totalAllowed / iterations;
        averageAllowedPerIteration.Should().BeLessThanOrEqualTo(_options.RequestsPerMinute);
        stopwatch.ElapsedMilliseconds.Should().BeLessThan(10000);
    }

    [Fact]
    public async Task RateLimiter_Should_Not_Degrade_Under_Sustained_Load()
    {
        // Arrange
        var duration = TimeSpan.FromSeconds(5);
        var requestDelay = TimeSpan.FromMilliseconds(10);
        var currentCount = 0L;

        SetupMockTransaction(ref currentCount);

        // Act
        var stopwatch = Stopwatch.StartNew();
        var responseTimes = new List<long>();

        while (stopwatch.Elapsed < duration)
        {
            var requestStopwatch = Stopwatch.StartNew();
            await _rateLimiter.CheckRateLimitAsync("sustained-client");
            requestStopwatch.Stop();

            responseTimes.Add(requestStopwatch.ElapsedMilliseconds);
            await Task.Delay(requestDelay);
        }

        stopwatch.Stop();

        // Assert
        var averageResponseTime = responseTimes.Average();
        var p95ResponseTime = responseTimes.OrderBy(x => x).ElementAt((int)(responseTimes.Count * 0.95));

        averageResponseTime.Should().BeLessThan(100);
        p95ResponseTime.Should().BeLessThan(200);
    }

    private void SetupMockTransaction(ref long currentCount)
    {
        var count = currentCount;

        _mockTransaction.Setup(t => t.SortedSetRemoveRangeByScoreAsync(
                It.IsAny<RedisKey>(), It.IsAny<double>(), It.IsAny<double>(),
                It.IsAny<Exclude>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(0L);

        _mockTransaction.Setup(t => t.SortedSetAddAsync(
                It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<double>(),
                It.IsAny<When>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);

        _mockTransaction.Setup(t => t.SortedSetLengthAsync(
                It.IsAny<RedisKey>(), It.IsAny<double>(), It.IsAny<double>(),
                It.IsAny<Exclude>(), It.IsAny<CommandFlags>()))
            .Returns(() => Task.FromResult(Interlocked.Increment(ref count)));

        _mockTransaction.Setup(t => t.KeyExpireAsync(
                It.IsAny<RedisKey>(), It.IsAny<TimeSpan?>(),
                It.IsAny<ExpireWhen>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);

        _mockTransaction.Setup(t => t.ExecuteAsync(It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);

        currentCount = count;
    }

    public void Dispose()
    {
        // Cleanup if needed
    }
}
