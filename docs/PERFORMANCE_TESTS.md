# Rate Limiter Performance Tests

## Overview

Comprehensive performance test suite for `RedisDistributedRateLimiter` to ensure it handles high concurrency, burst traffic, and sustained load correctly.

## Test Coverage

### 1. High Concurrency Test

**Test Name**: `RateLimiter_Should_Handle_HighConcurrency`

**Purpose**: Validates rate limiter behavior under 100 concurrent requests

**Assertions**:

- Correctly enforces 90 requests/minute limit
- Denies excess requests
- Completes within 5 seconds
- Logs all 100 requests at Debug level

### 2. Burst Traffic Test

**Test Name**: `RateLimiter_Should_Handle_BurstTraffic`

**Purpose**: Simulates sudden traffic spike with 150 simultaneous requests

**Assertions**:

- Allows only up to 90 requests
- Denies 60+ excess requests
- Maintains consistent limit and reset time across all responses
- Completes within 3 seconds

### 3. Accuracy Under Load Test

**Test Name**: `RateLimiter_Should_Maintain_Accuracy_Under_Load`

**Purpose**: Tests consistency across 10 iterations of 100 requests each

**Assertions**:

- Average allowed requests per iteration ≤ 90
- Maintains accuracy across multiple test cycles
- Completes 10 iterations within 10 seconds

### 4. Multiple Clients Test

**Test Name**: `RateLimiter_Should_Handle_MultipleClients_Concurrently`

**Purpose**: Validates independent rate limiting for 10 concurrent clients (50 requests each)

**Assertions**:

- Each client independently respects the 90 req/min limit
- No cross-client interference
- Handles 500 total requests (10 clients × 50 requests) within 5 seconds

### 5. Sustained Load Test

**Test Name**: `RateLimiter_Should_Not_Degrade_Under_Sustained_Load`

**Purpose**: Measures performance degradation under 5 seconds of continuous load

**Assertions**:

- Average response time < 100ms
- 95th percentile response time < 200ms
- Maximum response time < 500ms (no significant degradation)
- Consistent performance throughout test duration

## Performance Benchmarks

| Metric | Target | Test |
|--------|--------|------|
| 100 concurrent requests | < 5 seconds | High Concurrency |
| 150 burst requests | < 3 seconds | Burst Traffic |
| 1000 requests (10 iterations) | < 10 seconds | Accuracy Under Load |
| 500 requests (10 clients) | < 5 seconds | Multiple Clients |
| Average response time | < 100ms | Sustained Load |
| P95 response time | < 200ms | Sustained Load |
| Max response time | < 500ms | Sustained Load |

## Test Infrastructure

- **Mock Components**: Redis, Database, Transaction, Logger
- **Rate Limit Configuration**: 90 requests/minute, 10-second segment duration
- **Concurrency Management**: Uses `Interlocked` operations for thread-safe counters
- **Time Measurement**: `Stopwatch` for precise performance metrics

## Running the Tests

```bash
# Run all performance tests
dotnet test --filter "FullyQualifiedName~RedisDistributedRateLimiterPerformanceTests"

# Run specific test
dotnet test --filter "FullyQualifiedName~RateLimiter_Should_Handle_HighConcurrency"
```

## Test Results Summary

All tests validate:

- ✅ Correct rate limit enforcement (90 requests/minute)
- ✅ Thread-safe concurrent request handling
- ✅ Performance benchmarks met
- ✅ No degradation under sustained load
- ✅ Independent per-client rate limiting
- ✅ Accurate request counting with atomic operations

## Implementation Details

### Test File Location

`tests/StaxMcp.Tests.Unit/RateLimiting/RedisDistributedRateLimiterPerformanceTests.cs`

### Key Features

- Uses mocked Redis components for predictable, fast execution
- Mock setup simulates realistic Redis transaction behavior
- Performance thresholds are conservative to account for CI/CD environment variability
- All tests use async/await patterns matching production code

## Notes

- Tests are designed to run in any environment without external dependencies
- Mock configurations ensure deterministic behavior
- Performance targets are based on production requirements (90 req/min Stax API limit)
- All assertions use FluentAssertions for readable test output
