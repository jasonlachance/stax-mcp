# ADR-005: Health Check Strategy

**Date:** 2025-10-08  
**Status:** Accepted  
**Decision Makers:** Development Team  
**Tags:** #reliability #operations #monitoring

## Context

Azure Container Apps requires health probes for liveness and readiness checks. We need to design health checks that accurately reflect application health without adding unnecessary dependencies to the container image.

### Requirements

- Detect application deadlocks (liveness)
- Detect dependency failures (readiness)
- Minimal container image size impact
- Fast response time (<1s)

## Options Evaluated

### Option 1: HTTP Health Checks with curl/wget

Add `curl` or `wget` to container image for health checks:

```dockerfile
RUN apt-get update && apt-get install -y curl && rm -rf /var/lib/apt/lists/*
HEALTHCHECK CMD curl -f http://localhost:8080/health || exit 1
```

**Pros:**

- Standard approach
- Works with any HTTP endpoint
- Familiar tooling

**Cons:**

- Increases image size (~5-10MB)
- Adds attack surface
- Unnecessary for Container Apps

**Image Size Impact:** +8MB

### Option 2: Native Container Apps Health Probes

Configure health probes in Container Apps YAML/Bicep without HEALTHCHECK in Dockerfile:

```yaml
probes:
  liveness:
    httpGet:
      path: /health/live
      port: 8080
    initialDelaySeconds: 5
    periodSeconds: 30
  readiness:
    httpGet:
      path: /health/ready
      port: 8080
    initialDelaySeconds: 5
    periodSeconds: 10
```

**Pros:**

- No additional dependencies
- Smaller container image
- Native orchestrator integration
- More configuration options

**Cons:**

- Cannot test locally with `docker run`
- Requires orchestrator configuration

**Image Size Impact:** 0MB

### Option 3: Custom Health Check Binary

Build minimal Go/Rust health check binary:

**Pros:**

- Minimal size (~2MB)
- Fast execution

**Cons:**

- Additional build complexity
- Maintenance overhead
- Unnecessary for simple HTTP checks

## Decision

**Selected Approach:** Option 2 - Native Container Apps Health Probes

**Rationale:**

1. **Minimal Image Size:** No additional binaries or dependencies
2. **Security:** Reduced attack surface
3. **Native Integration:** Container Apps designed for this approach
4. **Flexibility:** More probe configuration options (timeout, thresholds)

### Health Endpoint Design

**Liveness Probe:** `/health/live`

- Checks if application is responsive
- Always returns 200 OK unless deadlocked
- No dependency checks

**Readiness Probe:** `/health/ready`

- Checks Key Vault connectivity
- Checks Redis connectivity (if enabled)
- Returns 503 if dependencies unhealthy

```csharp
builder.Services.AddHealthChecks()
    .AddCheck<KeyVaultHealthCheck>("keyvault", tags: new[] { "ready" })
    .AddRedis(
        builder.Configuration.GetConnectionString("Redis") ?? "",
        name: "redis",
        tags: new[] { "ready", "cache" });

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false // Always healthy
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});
```

## Consequences

### Positive

- Smallest possible container image
- Reduced security surface
- Native orchestrator features
- Separation of liveness vs readiness

### Negative

- Cannot test HEALTHCHECK locally with plain Docker
- Must use Container Apps for full validation

### Mitigations

For local testing:

```bash
# Test health endpoints manually
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
```

## Container Apps Configuration

```bicep
resource containerApp 'Microsoft.App/containerApps@2023-05-01' = {
  properties: {
    template: {
      containers: [{
        name: 'stax-mcp'
        image: '${acr.properties.loginServer}/stax-mcp:latest'
        probes: [
          {
            type: 'Liveness'
            httpGet: {
              path: '/health/live'
              port: 8080
            }
            initialDelaySeconds: 5
            periodSeconds: 30
            timeoutSeconds: 3
            failureThreshold: 3
          }
          {
            type: 'Readiness'
            httpGet: {
              path: '/health/ready'
              port: 8080
            }
            initialDelaySeconds: 5
            periodSeconds: 10
            timeoutSeconds: 3
            failureThreshold: 3
            successThreshold: 1
          }
        ]
      }]
    }
  }
}
```

## Validation

- [x] Health endpoints return correct status codes
- [ ] Liveness probe detects application deadlock
- [ ] Readiness probe detects Key Vault failure
- [ ] Readiness probe detects Redis failure
- [ ] Container Apps restarts on liveness failure
- [ ] Container Apps removes from load balancer on readiness failure

## References

- [Container Apps Health Probes](https://learn.microsoft.com/en-us/azure/container-apps/health-probes)
- [ASP.NET Core Health Checks](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks)
