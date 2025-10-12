# ADR-003: Container Performance Optimization

**Status:** Accepted  
**Date:** 2025-10-08  
**Authors:** Development Team  
**Related ADRs:** [ADR-001 (Technology Stack)](adr-001-technology-stack.md), [ADR-002 (MCP SDK Selection)](adr-002-mcp-sdk-selection.md)

## Context

The StaxMcp.Api application will be deployed as a containerized service in Azure Container Apps. Container startup performance and image size directly impact:

- **Cold start latency**: Time from container creation to first request served
- **Deployment speed**: Time to pull image and start new instances
- **Scaling responsiveness**: Time to scale out during traffic spikes
- **Resource costs**: Image storage and bandwidth costs

.NET 8 provides multiple optimization strategies with different trade-offs:

### Option 1: ReadyToRun (R2R) Compilation

- **Mechanism**: Pre-compiles assemblies to native code at publish time
- **Startup**: ~40-50% faster cold starts
- **Image Size**: 30-50% larger images (~50-75MB increase)
- **Build Time**: Longer publish times
- **Runtime**: Slightly slower after warmup vs JIT-optimized code

### Option 2: Tiered Compilation (Default)

- **Mechanism**: Quick JIT  Optimized JIT after warmup
- **Startup**: Baseline performance
- **Image Size**: Baseline size (~120-150MB)
- **Build Time**: Fastest publish
- **Runtime**: Best performance after warmup

### Option 3: Assembly Trimming

- **Mechanism**: Removes unused framework assemblies
- **Startup**: Similar to tiered compilation
- **Image Size**: 40-60% smaller (~70-90MB)
- **Build Time**: Moderate
- **Runtime**: Risk of runtime errors if trimming too aggressive

### Performance Targets

Based on Azure Container Apps SLA and MCP protocol requirements:

- **Cold Start**: < 5 seconds (target: 3 seconds)
- **First Request**: < 500ms after container ready
- **Image Size**: < 150MB (target: 120MB)
- **Memory Usage**: < 256MB baseline (enables higher density)

## Decision

**Use ReadyToRun (R2R) compilation with conservative trimming for production builds.**

We will configure the following optimization settings:

```xml
<PropertyGroup Condition="'$(Configuration)' == 'Release'">
  <!-- Enable ReadyToRun compilation -->
  <PublishReadyToRun>true</PublishReadyToRun>
  
  <!-- Enable conservative trimming -->
  <PublishTrimmed>true</PublishTrimmed>
  <TrimMode>partial</TrimMode>
  
  <!-- Optimize for size without sacrificing reliability -->
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
  <DebuggerSupport>false</DebuggerSupport>
  
  <!-- Keep tiered compilation for warmup optimization -->
  <TieredCompilation>true</TieredCompilation>
  <TieredCompilationQuickJit>true</TieredCompilationQuickJit>
</PropertyGroup>
```

### Development vs Production Configuration

**Development (Debug):**

- Standard JIT compilation (fast builds, full debugging)
- No trimming (all assemblies available)
- No R2R (simplest debugging experience)

**Production (Release):**

- R2R compilation (fast startup)
- Partial trimming (size reduction without breaking reflection)
- Compression enabled (smaller images)
- Tiered compilation (continued optimization after startup)

## Rationale

### Why ReadyToRun?

1. **Cold Start Priority**: MCP servers need to respond quickly after deployment/scaling
2. **Acceptable Size Trade-off**: 30-50MB increase is worth 40-50% startup improvement
3. **Production Proven**: R2R is stable and widely used in .NET 8 applications
4. **Compatible with Trimming**: Can combine with partial trimming for balanced optimization

### Why Partial Trimming?

1. **Size Reduction**: 15-25% smaller images without R2R overhead
2. **Low Risk**: Partial mode preserves reflection-heavy assemblies (Azure SDK, JSON serialization)
3. **Framework Support**: .NET 8 framework libraries are trimming-safe
4. **Testing Coverage**: Can validate trimmed builds in staging before production

### Why Not Aggressive Trimming?

1. **Azure SDK Risk**: Azure.Identity and Key Vault SDK use reflection
2. **OpenTelemetry Risk**: Instrumentation uses dynamic loading
3. **MCP SDK Unknown**: ModelContextProtocol.AspNetCore trimming behavior unverified
4. **Debugging Difficulty**: Runtime errors from over-trimming are hard to diagnose

### Why Keep Tiered Compilation?

1. **Best of Both Worlds**: R2R for startup, JIT for peak performance
2. **Long-Running Workload**: MCP servers run continuously, benefit from JIT optimization
3. **Minimal Overhead**: Tiered compilation adds ~5-10MB, negligible vs R2R
4. **Recommended Practice**: Microsoft recommends R2R + Tiered for server workloads

## Consequences

### Positive

 **Fast Cold Starts**: 3-4 second container startup (vs 5-7 seconds baseline)  
 **Responsive Scaling**: Quick scale-out during traffic spikes  
 **Moderate Image Size**: ~140-160MB (vs 120-150MB baseline, 180-220MB with aggressive R2R)  
 **Production Reliability**: Conservative approach minimizes runtime errors  
 **Peak Performance**: Tiered compilation optimizes hot paths after warmup  

### Negative

 **Larger Images**: 30-40% larger than minimal trimmed images  
 **Slower Builds**: R2R adds 15-30 seconds to publish time  
 **Storage Costs**: Additional ~40MB per image in Azure Container Registry  
 **Testing Requirement**: Must validate trimmed builds in staging environment  

### Neutral

- Development builds remain fast and debuggable (no R2R/trimming)
- Production builds require Release configuration
- Image size still within Azure Container Apps limits (max 10GB)

## Implementation

### Dockerfile Configuration

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["src/StaxMcp.Api/StaxMcp.Api.csproj", "StaxMcp.Api/"]
COPY ["src/StaxMcp.Core/StaxMcp.Core.csproj", "StaxMcp.Core/"]
COPY ["src/StaxMcp.Infrastructure/StaxMcp.Infrastructure.csproj", "StaxMcp.Infrastructure/"]
COPY ["src/StaxMcp.Tools/StaxMcp.Tools.csproj", "StaxMcp.Tools/"]
RUN dotnet restore "StaxMcp.Api/StaxMcp.Api.csproj"

COPY src/ .
RUN dotnet publish "StaxMcp.Api/StaxMcp.Api.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:PublishReadyToRun=true \
    /p:PublishTrimmed=true \
    /p:TrimMode=partial

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Health check
HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
  CMD curl -f http://localhost:8080/health || exit 1

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "StaxMcp.Api.dll"]
```

### Testing Strategy

1. **Build Validation**: Verify no trimming warnings during publish
2. **Startup Testing**: Measure cold start time in staging environment
3. **Functional Testing**: Run full integration test suite against trimmed build
4. **Performance Testing**: Compare warmup performance vs Debug builds
5. **Monitoring**: Track container startup metrics in production

### Monitoring Metrics

- Container startup time (Azure Container Apps metrics)
- First request latency after startup
- Memory usage baseline and peak
- Image pull time (Azure Container Registry)

## Alternatives Considered

### 1. Native AOT (Ahead-of-Time)

**Rejected**: Too aggressive for this application

- **Pros**: Smallest images (~30-50MB), fastest startup (<1s)
- **Cons**: Many Azure SDK packages incompatible, requires significant code changes
- **Decision**: Premature optimization for current requirements

### 2. No Optimization (Tiered Compilation Only)

**Rejected**: Doesn't meet cold start targets

- **Pros**: Simplest, smallest images
- **Cons**: 5-7 second cold starts exceed 5s SLA target
- **Decision**: Unacceptable startup latency for scaling scenarios

### 3. Aggressive Trimming (Full Mode)

**Rejected**: Too risky for production

- **Pros**: 50-60% smaller images (~60-80MB)
- **Cons**: High risk of runtime errors with Azure SDK and reflection-heavy code
- **Decision**: Not worth the debugging and reliability risks

## Review Schedule

- **Re-evaluate**: After 3 months of production operation
- **Triggers**:
  - Container startup time consistently exceeds 4 seconds
  - Image size exceeds 200MB
  - Native AOT support improves for Azure SDK
  - .NET 9 introduces new optimization options

## References

- [.NET ReadyToRun Compilation](https://learn.microsoft.com/dotnet/core/deploying/ready-to-run)
- [.NET Assembly Trimming](https://learn.microsoft.com/dotnet/core/deploying/trimming/trim-self-contained)
- [Azure Container Apps Performance Best Practices](https://learn.microsoft.com/azure/container-apps/performance)
- [.NET Container Optimization Guide](https://learn.microsoft.com/dotnet/core/docker/publish-as-container)
