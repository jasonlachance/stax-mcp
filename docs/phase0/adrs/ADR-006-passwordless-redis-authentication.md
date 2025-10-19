# ADR-006: Passwordless Redis Authentication with Managed Identity

## Status

**Accepted** - October 16, 2025

## Context

The initial infrastructure implementation used password-based authentication for Azure Cache for Redis, with connection strings containing passwords stored in ARM template secrets. This approach had several security concerns:

1. **Password Exposure**: Redis password exposed during ARM template deployment via `listKeys()` function
2. **Secret Storage**: Connection string with embedded password stored in Container App secrets configuration
3. **No Auto-Rotation**: If Redis key rotates, Container App secret becomes stale requiring manual update
4. **Visibility**: Connection string with password visible in Azure Portal secrets blade
5. **Security Best Practice**: Industry trend toward zero-trust, passwordless authentication

### Security Analysis

**Previous Implementation**:

```json
"secrets": [
  {
    "name": "redis-connection",
    "value": "[concat(variables('redisName'), '.redis.cache.windows.net:6380,password=',
           listKeys(...).primaryKey, ',ssl=True,abortConnect=False')]"
  }
]
```

**Problems**:

- Password retrieved at deployment time and stored in plain text (encrypted at rest)
- ARM template outputs may log connection strings
- No integration with Azure AD/managed identity
- Violates principle of least privilege (shared key provides full Redis access)

## Decision

We will implement **passwordless Redis authentication** using Azure Cache for Redis managed identity support (API version `2024-03-01`).

### Architecture Changes

1. **Remove Password-Based Connection String**:
   - Remove `secrets` configuration from Container App
   - Remove `listKeys()` function call from ARM template
   - Update Redis connection string to omit password parameter

2. **Add Redis Access Policy Assignment**:
   - Grant Container App managed identity "Data Contributor" access to Redis
   - Use RBAC-based access control via access policy assignments
   - Leverage system-assigned managed identity (already configured)

3. **Update Application Configuration**:
   - Redis connection string: `{redis-name}.redis.cache.windows.net:6380,ssl=True,abortConnect=False`
   - Application code uses managed identity token for authentication (handled by StackExchange.Redis with Azure.Identity integration)

### Implementation

**ARM Template Changes**:

```json
{
  "type": "Microsoft.Cache/redis/accessPolicyAssignments",
  "apiVersion": "2024-03-01",
  "name": "[concat(variables('redisName'), '/redis-data-contributor-assignment')]",
  "dependsOn": [
    "[resourceId('Microsoft.Cache/Redis', variables('redisName'))]",
    "[resourceId('Microsoft.App/containerApps', variables('containerAppName'))]"
  ],
  "properties": {
    "accessPolicyName": "Data Contributor",
    "objectId": "[reference(resourceId('Microsoft.App/containerApps', variables('containerAppName')), '2023-05-01', 'full').identity.principalId]",
    "objectIdAlias": "stax-mcp-container-app"
  }
}
```

**Connection String** (no password):

```json
{
  "name": "Redis__ConnectionString",
  "value": "[concat(variables('redisName'), '.redis.cache.windows.net:6380,ssl=True,abortConnect=False')]"
}
```

## Consequences

### Positive

1. **Zero Passwords**: No passwords stored anywhere in infrastructure or configuration
2. **Improved Security Posture**: Eliminates password exposure, rotation complexity, and shared key vulnerabilities
3. **Azure AD Integration**: Managed identity provides auditable, traceable access
4. **Automatic Token Management**: Azure SDK handles token acquisition and renewal
5. **Consistent RBAC**: All Azure resources use managed identity (ACR, Key Vault, Redis)
6. **Simplified Rotation**: No manual credential rotation needed
7. **Compliance**: Aligns with Azure security best practices and zero-trust principles

### Negative

1. **API Version Dependency**: Requires Azure Cache for Redis API version `2024-03-01` (preview feature as of Oct 2025)
2. **Application Changes Required**: Application must use Azure.Identity SDK for token-based authentication
3. **Debugging Complexity**: Troubleshooting authentication issues requires understanding managed identity flow
4. **Local Development**: Requires separate strategy for local development (Docker secrets or local Redis without auth)

### Mitigation Strategies

1. **API Version Stability**: Monitor Azure Cache for Redis API changelog for GA announcement
2. **Application Code**: Implement Azure.Identity integration with StackExchange.Redis:

   ```csharp
   // Register IConnectionMultiplexer with token authentication
   builder.Services.AddSingleton<IConnectionMultiplexer>(sp => {
       var configurationOptions = ConfigurationOptions.Parse(connectionString);
       var credential = new DefaultAzureCredential();
       configurationOptions.ConfigureForAzureWithTokenCredentialAsync(credential)
           .GetAwaiter().GetResult();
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

3. **Local Development**: Use Docker Compose with local Redis (no authentication) or Docker secrets for simulation
4. **Documentation**: Comprehensive troubleshooting guide for managed identity authentication issues

## Alternatives Considered

### Alternative 1: Key Vault Secret Reference

**Approach**: Store Redis connection string (with password) in Key Vault, reference in Container App

```json
"secrets": [
  {
    "name": "redis-connection",
    "keyVaultUrl": "https://kv-name.vault.azure.net/secrets/redis-connection-string",
    "identity": "system"
  }
]
```

**Pros**:

- Centralized secret management
- Automatic secret sync
- Audit trail in Key Vault

**Cons**:

- Still uses password-based authentication
- Requires secret rotation strategy
- Password still exposed via `listKeys()`

**Decision**: Rejected. While this improves secret storage, it doesn't eliminate passwords.

### Alternative 2: VNet Integration with Private Endpoint

**Approach**: Use VNet integration and private endpoints to secure Redis access

**Pros**:

- Network-level security
- No public internet exposure

**Cons**:

- Still requires password authentication
- Increased cost (private endpoints ~$7.30/month per endpoint)
- More complex networking configuration

**Decision**: Deferred. Can be combined with passwordless authentication for defense-in-depth.

### Alternative 3: Keep Current Implementation

**Approach**: Continue using password-based authentication with ARM template secrets

**Pros**:

- Simple implementation
- Well-documented pattern

**Cons**:

- Password exposure during deployment
- Manual rotation required
- Doesn't follow security best practices
- Violates zero-trust principles

**Decision**: Rejected. Security concerns outweigh simplicity benefits.

## Implementation Plan

### Phase 1: ARM Template Update (Completed)

- [x] Add Redis access policy assignment resource
- [x] Remove password-based secrets configuration
- [x] Update Redis connection string environment variable
- [x] Test ARM template deployment

### Phase 2: Application Code Update (Completed)

- [x] Add Azure.Identity NuGet package (Microsoft.Azure.StackExchangeRedis)
- [x] Update Redis configuration to use `DefaultAzureCredential`
- [x] Implement `ConfigureForAzureWithTokenCredentialAsync()` with Azure endpoint detection
- [x] Configure distributed cache to use singleton pattern with token-authenticated connection
- [x] Test managed identity authentication in Azure Container Apps
- [x] Validate production deployment with managed identity (October 19, 2025)

### Phase 3: Documentation (Completed)

- [x] Update infrastructure README with passwordless authentication details
- [x] Create Docker secrets guide for local development
- [x] Document troubleshooting steps for managed identity issues
- [x] Update security section in README

### Phase 4: Validation

- [ ] Deploy to staging environment
- [ ] Verify Redis connectivity with managed identity
- [ ] Load test to ensure performance parity
- [ ] Security audit of credential flow

## References

- [Azure Cache for Redis - Managed Identity Authentication](https://learn.microsoft.com/azure/azure-cache-for-redis/cache-azure-active-directory-for-authentication)
- [Azure.Identity SDK Documentation](https://learn.microsoft.com/dotnet/api/azure.identity)
- [StackExchange.Redis with Azure AD](https://github.com/StackExchange/StackExchange.Redis/blob/main/docs/TokenBasedAuthentication.md)
- [Container Apps Managed Identity](https://learn.microsoft.com/azure/container-apps/managed-identity)
- [Zero Trust Security Model](https://learn.microsoft.com/security/zero-trust/)

## Related ADRs

- [ADR-001: Rate Limiting Approach](ADR-001-rate-limiting-approach.md) - Uses Redis for rate limit storage
- [ADR-004: Distributed Caching Strategy](ADR-004-distributed-caching-strategy.md) - Redis as cache backend
- [ADR-005: Health Check Strategy](ADR-005-health-check-strategy.md) - Health checks for Redis connectivity

## Review & Update

**Next Review Date**: January 16, 2026 (3 months)

**Update Trigger Events**:

- Azure Cache for Redis managed identity reaches GA
- Security incident involving credential exposure
- Performance issues with token-based authentication
- Azure deprecation of password-based authentication
