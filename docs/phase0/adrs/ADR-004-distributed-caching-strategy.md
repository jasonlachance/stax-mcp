# ADR-004: Distributed Caching Strategy

**Date:** 2025-10-08
**Updated:** 2025-10-17 (Migrated to Azure Managed Redis)
**Status:** Accepted
**Decision Makers:** Development Team
**Tags:** #performance #caching #scalability

## Context

The Stax MCP Server queries read-only data from Stax API. Caching can significantly reduce API calls and improve response times. With auto-scaling (1-10 replicas), we need a caching strategy that works correctly across instances.

### Requirements

- Reduce Stax API calls by 50%+
- Cache hit rate >60%
- Support auto-scaling
- Cost-effective

### Cache Expiration Requirements

- Transaction details: 10 minutes
- Transaction lists: 5 minutes
- Payment methods: 15 minutes
- Invoice details: 10 minutes
- Invoice lists: 2 minutes

## Options Evaluated

### Option 1: In-Memory Caching (IMemoryCache)

**Pros:**

- No external dependencies
- Zero cost
- Fastest access (<1ms)
- Simple implementation

**Cons:**

- Cache per replica (duplicated data)
- Cache warming on scale-out
- Inefficient memory usage

**Cost:** $0/month

### Option 2: Distributed Cache (Azure Managed Redis)

**Pros:**

- Shared cache across replicas
- Single source of truth
- Better cache hit rates
- Supports cache invalidation
- Enterprise features (RedisJSON, clustering)
- Microsoft-managed service

**Cons:**

- Additional cost
- Network latency (~2-5ms)
- Redis dependency

**Cost:** Azure Managed Redis (Enterprise E10) ~$450/month (2 vCores, 13GB memory)

**Note:** Migrated from Azure Cache for Redis to Azure Managed Redis on 2025-10-17 due to Microsoft's announcement retiring all Azure Cache for Redis SKUs.

### Option 3: No Caching

**Pros:**

- Simplest implementation
- No stale data concerns

**Cons:**

- Higher Stax API usage
- Slower response times
- Risk of rate limiting

## Decision

**Selected Approach:** Option 2 - Distributed Cache with Azure Managed Redis (Enterprise E10)

**Migration Note:** Originally planned for Azure Cache for Redis Basic C0 ($15/month), but migrated to Azure Managed Redis Enterprise E10 on 2025-10-17 following Microsoft's retirement announcement of all Azure Cache for Redis SKUs.

**Rationale:**

1. **Efficiency:** Shared cache reduces total memory footprint
2. **Performance:** Higher cache hit rates (60%+ vs 40% with per-replica caching)
3. **Cost Synergy:** Already using Redis for rate limiting
4. **Scalability:** Cache effectiveness doesn't degrade with more replicas

### Implementation

```csharp
// Register IConnectionMultiplexer with Azure Managed Identity token authentication
builder.Services.AddSingleton<IConnectionMultiplexer>(sp => {
    var configurationOptions = ConfigurationOptions.Parse(redisConnection);
    if (isAzureRedis) {
        var credential = new DefaultAzureCredential();
        configurationOptions.ConfigureForAzureWithTokenCredentialAsync(credential)
            .GetAwaiter().GetResult();
    }
    return ConnectionMultiplexer.Connect(configurationOptions);
});

// Configure distributed cache to use the token-authenticated connection
builder.Services.AddSingleton<IDistributedCache>(sp => {
    var multiplexer = sp.GetRequiredService<IConnectionMultiplexer>();
    return new RedisCache(new RedisCacheOptions {
        ConnectionMultiplexerFactory = () => Task.FromResult(multiplexer),
        InstanceName = "StaxMcp:"
    });
});
```

## Consequences

### Positive

- 60%+ cache hit rate expected
- Reduced Stax API calls
- Faster response times (cached: <100ms, uncached: <2s)
- No additional Redis cost (shared with rate limiting)

### Negative

- Network latency overhead (~2-5ms per cache operation)
- Redis outage affects cache availability
- Requires cache key design and invalidation strategy

### Risks & Mitigations

| Risk | Mitigation |
|------|------------|
| Stale cache data | Use conservative TTLs (2-15 minutes based on data volatility) |
| Redis unavailable | Fail-through to API; implement circuit breaker |
| Cache stampede | Use lock-based cache warming for popular keys |

## Validation

- [ ] Cache hit rate measured (target: >60%)
- [ ] API call reduction validated (target: >50%)
- [ ] Redis failover tested
- [ ] Memory usage compared (distributed vs in-memory)

## References

- [Distributed Caching in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/distributed)
- [Azure Managed Redis](https://learn.microsoft.com/en-us/azure/redis/overview/)
