# ADR-001: Rate Limiting Approach

**Date:** 2025-10-08
**Updated:** 2025-10-17 (Migrated to Azure Managed Redis)
**Status:** Accepted
**Decision Makers:** Development Team
**Tags:** #performance #scalability #architecture

## Context

The Stax MCP Server must enforce rate limiting to comply with Stax API's limit of 100 requests/minute. With Azure Container Apps auto-scaling (1-10 replicas), we need a rate limiting strategy that works correctly across multiple instances.

### Requirements

- Stay within Stax API limit: 90 req/min (90% safety margin)
- Support auto-scaling (1-10 replicas)
- Low latency overhead (<10ms p95)
- Cost-effective for development and production

### Options Evaluated

#### Option 1: Per-Replica In-Memory Rate Limiting

**Pros:**

- No external dependencies
- Zero infrastructure cost
- Lowest latency (<1ms)
- Simple implementation with ASP.NET Core built-in middleware

**Cons:**

- Inaccurate with multiple replicas (N replicas = N  90 req/min effective limit)
- Risk of violating Stax API limits during scale-out
- Only suitable for single-replica deployments

**Cost:** $0/month

#### Option 2: Redis-Based Distributed Rate Limiting

**Pros:**

- Accurate across all replicas
- Centralized enforcement
- Low latency (~2-5ms per check)
- Supports advanced patterns (sliding window, token bucket)

**Cons:**

- Adds Redis dependency
- Infrastructure cost for Basic tier
- Additional operational complexity
- Requires connection pooling and failover handling

**Cost:** Azure Managed Redis (Enterprise B0) ~$12/month (shared with caching - ADR-004)

**Note:** Updated 2025-10-17 - Migrated from Azure Cache for Redis Basic C0 ($15/month) to Azure Managed Redis Enterprise B0 ($12/month) following Microsoft's retirement announcement.

#### Option 3: Ingress-Level Rate Limiting (Azure Front Door/APIM)

**Pros:**

- Centralized enforcement before traffic reaches containers
- No application code changes needed
- Built-in DDoS protection
- Advanced routing and caching capabilities

**Cons:**

- Significantly higher cost
- Less granular control (per-IP vs per-user)
- Cannot differentiate between MCP tools or operations
- Overkill for read-only MCP server

**Cost:** Azure Front Door Standard ~$35/month + $0.06/GB egress

## Decision

**Selected Approach:** Option 2 - Redis-Based Distributed Rate Limiting

**Rationale:**

1. **Correctness:** With auto-scaling enabled, in-memory rate limiting would allow up to 900 req/min (10 replicas  90), violating Stax API limits and risking HTTP 429 errors
2. **Shared Infrastructure:** Redis is already required for distributed caching (ADR-004), so rate limiting adds zero incremental cost - total infrastructure cost is $237/month for Azure Managed Redis Enterprise B0
3. **Flexibility:** Allows per-tool or per-customer rate limiting in future phases
4. **Development Experience:** Can use in-memory rate limiting for local development (single replica), switch to Redis for staging/production

### Implementation Details

**Development Environment:**

```csharp
if (builder.Configuration.GetValue<bool>("RateLimiting:UseDistributed"))
{
    // Redis-based distributed rate limiting
    // Note: IConnectionMultiplexer is registered as singleton with Azure Managed Identity
    // token authentication (see ADR-006). IDistributedCache is registered as singleton
    // using that multiplexer (see ADR-004). Rate limiting uses the same infrastructure.
    builder.Services.AddDistributedRateLimiter();
}
else
{
    // In-memory rate limiting (development only)
    builder.Services.AddRateLimiter(options =>
    {
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(/*...*/);
    });
}
```

**Production Configuration:**

- Redis: Azure Managed Redis Enterprise E10 (13GB, clustering enabled, RedisJSON support)
- Rate Limit: 90 requests per minute (sliding window)
- Segments: 6 (10-second windows)
- Connection Pooling: Minimum 5, Maximum 50 connections

## Consequences

### Positive

- Accurate rate limiting across all replicas
- Prevents Stax API HTTP 429 errors
- Supports future per-customer rate limiting
- Low latency overhead (~2-5ms)
- Development environment remains simple (no Redis required)

### Negative

- Adds Redis dependency to production environment
- Additional $15/month infrastructure cost
- Requires monitoring Redis health and connection pool
- Failover scenarios need graceful degradation (fail-open vs fail-closed decision needed)

### Risks & Mitigations

| Risk | Mitigation |
|------|------------|
| Redis outage causes rate limiter failure | Implement circuit breaker pattern; fail-open to allow requests during Redis outage (accept temporary over-limit risk) |
| Connection pool exhaustion | Set conservative max connections (50); monitor pool metrics; alert on >80% utilization |
| Redis latency spikes | Use connection multiplexer; enable connection pooling; set 5s timeout |

## Validation

- [x] Redis connection pooling tested with 100 concurrent requests
- [ ] Rate limiting accuracy validated with 10 replicas
- [ ] Failover behavior tested (Redis unavailable scenario)
- [ ] Latency overhead measured (<10ms p95 requirement)

## Alternative for Future Consideration

If cost becomes a concern or scale increases significantly, revisit **Azure API Management** which provides:

- Built-in rate limiting policies
- API versioning and transformation
- Developer portal and API documentation
- Cost: $140/month (Developer tier)

This would only make sense if we add multiple MCP servers or expose APIs to external developers.

## References

- [ASP.NET Core Rate Limiting](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit)
- [Azure Cache for Redis Best Practices](https://learn.microsoft.com/en-us/azure/azure-cache-for-redis/cache-best-practices)
- [Stax API Rate Limits](https://api-docs.staxpayments.com/reference/rate-limiting)
