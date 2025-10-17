# ADR-007: Docker Compose Health Check Strategy for Chiseled Ubuntu Images

**Status:** Accepted
**Date:** 2025-10-16
**Decision Maker:** Architecture Team
**Category:** Infrastructure, Security, Developer Experience

## Context

The Stax MCP API uses Chiseled Ubuntu container images, which are ultra-minimal container images that exclude all unnecessary components including shell, package managers, and common utilities like curl/wget. This approach significantly reduces attack surface and image size, aligning with security best practices.

However, Docker Compose health checks (`healthcheck` directive) typically rely on executing commands within the container (e.g., `curl http://localhost:8080/health`), which requires:

1. A shell to execute the command (`/bin/sh`, `/bin/bash`)
2. HTTP client utilities (`curl`, `wget`)
3. Associated shared libraries and dependencies

None of these exist in Chiseled Ubuntu images by design.

### Current State

- **Production (Kubernetes)**: Uses HTTP-based readiness and liveness probes that make external HTTP requests to the container without requiring exec. These work perfectly with Chiseled Ubuntu.
- **Development (Docker Compose)**: No health check configured, which means:
  - `docker-compose ps` doesn't show health status
  - `depends_on` with health conditions cannot be used
  - Developers must manually verify service readiness

### Business Impact

- **Security**: Primary concern - every binary added to production images increases attack surface
- **Developer Experience**: Minor inconvenience - local development requires manual health verification
- **CI/CD**: No impact - integration tests can use external health checks or wait strategies
- **Production**: No impact - Kubernetes probes work perfectly

## Decision

**We will accept the limitation and not implement Docker Compose health checks for the Stax MCP API service.**

We will clearly document this decision and provide alternative verification methods for local development.

## Options Considered

### Option 1: Add wget Binary from Multi-Stage Build

**Approach:** Copy wget binary and required shared libraries from a builder stage into the final Chiseled Ubuntu image.

**Pros:**

- Minimal footprint (~2-3MB total)
- Native Docker health check support
- No additional containers
- Fast health checks
- Familiar pattern

**Cons:**

- Compromises minimal image philosophy
- Adds security attack surface
- Requires dependency management for shared libraries
- Increases build complexity
- Contradicts Chiseled Ubuntu's purpose
- Maintenance burden for binary updates

**Why Rejected:** Fundamentally contradicts the security posture that Chiseled Ubuntu provides. Every binary added is potential attack surface.

### Option 2: Sidecar Health Checker Container

**Approach:** Run a lightweight companion container (e.g., Alpine with curl) that performs health checks against the API container.

**Pros:**

- Preserves minimal API image
- Separation of concerns
- Flexible tooling options
- Independent updates
- True to Chiseled philosophy

**Cons:**

- Resource overhead (~50-100MB per instance)
- Architectural complexity
- Not natively supported in Docker Compose
- Network dependency
- Debugging difficulty
- Additional deployment configuration
- Wasteful for local development

**Why Rejected:** Excessive complexity and resource overhead for minimal benefit in local development environment.

### Option 3: Accept Limitation and Document Clearly (SELECTED)

**Approach:** Acknowledge that Docker Compose health checks are incompatible with ultra-minimal images; rely on Kubernetes probes in production and manual verification in development.

**Pros:**

- Zero compromise on security
- No additional complexity
- Production-ready (K8s probes work perfectly)
- Honest engineering acknowledging trade-offs
- Focus on what matters (production > local convenience)
- No maintenance burden
- Clear architectural boundaries

**Cons:**

- No Docker Compose health status
- Manual verification needed in development
- Less intuitive for new developers
- Cannot use health-based `depends_on`

**Why Selected:** Best balance of security, simplicity, and production readiness. The limitation affects only local development, where the inconvenience is minor.

## Consequences

### Positive

1. **Security Maintained**: Preserves Chiseled Ubuntu's minimal attack surface
2. **Production Optimal**: Kubernetes health probes work perfectly with HTTP-based checks
3. **Clear Architecture**: Explicit separation between production and development concerns
4. **No Technical Debt**: No compromises to maintain or undo later
5. **Honest Documentation**: Trade-offs are transparent and well-explained

### Negative

1. **Developer Workflow**: Developers must manually verify service readiness
2. **Startup Coordination**: Cannot use `depends_on` with health conditions in Docker Compose
3. **Documentation Burden**: Must clearly explain why and provide alternatives

### Mitigations

1. **Clear Documentation**: Added comprehensive comments in docker-compose.yml explaining:
   - Why no health check exists
   - How to manually verify (curl command)
   - Expected startup time (5-10 seconds)
   - Where production health checks are (Kubernetes)

2. **Developer Guidance**: Provide simple verification methods:

   ```bash
   # Check if API is ready
   curl http://localhost:8080/health/ready

   # Watch logs for readiness
   docker-compose logs -f stax-mcp-api

   # View container status
   docker-compose ps
   ```

3. **Fast Startup**: API typically ready in 5-10 seconds, minimizing wait time

4. **Service Dependencies**: Redis has health check; API starts after Redis is healthy

## Implementation

1. ✅ Document in docker-compose.yml with clear explanation
2. ✅ Create this ADR for future reference
3. ⏳ Update README.md with local development verification steps
4. ⏳ Add to developer onboarding documentation

## Alternative Verification Methods

For developers working locally:

```bash
# Method 1: Manual health check
curl http://localhost:8080/health/ready

# Method 2: Watch logs
docker-compose logs -f stax-mcp-api

# Method 3: Wait script (for automation)
timeout 30 bash -c 'until curl -f http://localhost:8080/health/ready; do sleep 2; done'

# Method 4: Docker inspect
docker inspect stax-mcp-api --format='{{.State.Status}}'
```

## Review Conditions

This decision should be revisited if:

1. **Security landscape changes**: If health check binaries can be verified/signed differently
2. **Chiseled Ubuntu evolves**: If Microsoft provides official health check solutions
3. **Docker Compose enhances**: If external HTTP health checks become native
4. **Team feedback**: If manual verification creates significant productivity loss (unlikely)

## Related Decisions

- ADR-001: Rate Limiting Approach
- ADR-002: MCP SDK Selection
- ADR-003: Container Performance Optimization
- ADR-004: Distributed Caching Strategy
- ADR-005: Health Check Strategy (Kubernetes)

## References

- [Chiseled Ubuntu Documentation](https://github.com/canonical/chisel)
- [Docker Compose Health Check Documentation](https://docs.docker.com/compose/compose-file/compose-file-v3/#healthcheck)
- [Kubernetes Probes Best Practices](https://kubernetes.io/docs/tasks/configure-pod-container/configure-liveness-readiness-startup-probes/)
- Project: `infrastructure/kubernetes/deployment.yaml` (lines 59-82 - working health probes)
- Project: `infrastructure/docker/docker-compose.yml` (documentation comments)

## Notes

This decision exemplifies the principle of **"secure by default, convenient when possible"** rather than **"convenient by default, secure when required"**. In modern cloud-native architectures, the production environment (Kubernetes) is the primary concern, and local development environments should reflect production constraints rather than paper over them with convenience layers that don't exist in production.

The manual verification required in Docker Compose actually provides a more accurate representation of how the system behaves in production, where external monitoring systems (Prometheus, Application Insights) perform similar external health checks rather than relying on in-container tooling.
