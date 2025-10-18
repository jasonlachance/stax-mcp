# Stax Payments MCP Server

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![MCP](https://img.shields.io/badge/MCP-Compatible-green)](https://modelcontextprotocol.io/)

A **read-only** Model Context Protocol (MCP) server that provides secure, observable access to Stax Payments API data. Built with C#/.NET 8, featuring enterprise-grade resilience, Azure Key Vault integration, and comprehensive OpenTelemetry instrumentation.

## 🎯 Overview

This MCP server exposes Stax Payments API functionality through a secure, read-only interface, enabling AI assistants and applications to query payment transactions, invoices, and generate financial reports without the risk of data modification.

### Key Features

- **🔒 Read-Only Design**: No data mutation - queries only
- **🛡️ Secure by Default**: Azure Key Vault for secrets management
- **🔄 Resilient**: Polly-powered retry policies, circuit breakers, and timeouts
- **📊 Observable**: Full OpenTelemetry instrumentation for distributed tracing
- **⚡ Performant**: Response caching and optimized query patterns
- **🎯 Type-Safe**: Strongly-typed C# models with FluentValidation

## 🚀 Quick Start

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or later
- [Docker Desktop](https://www.docker.com/products/docker-desktop) (for containerized deployment)
- Azure subscription (for Key Vault and Container Apps)
- Stax Payments account with read-only API key

### Installation

```bash
# Clone the repository
git clone https://github.com/jasonlachance/stax-mcp.git
cd stax-mcp

# Restore dependencies
dotnet restore

# Build the solution
dotnet build
```

### Configuration

1. **Set up Azure Key Vault**:

   ```bash
   # Create a Key Vault (or use existing)
   az keyvault create --name stax-mcp-kv --resource-group your-rg --location eastus

   # Store your Stax API key
   az keyvault secret set --vault-name stax-mcp-kv --name stax-readonly-api-key --value "your-api-key"
   ```

2. **Configure application settings**:

   Update `src/StaxMcp.Api/appsettings.json`:

   ```json
   {
     "AzureKeyVault": {
       "VaultUri": "https://stax-mcp-kv.vault.azure.net/"
     },
     "Stax": {
       "BaseUrl": "https://apiprod.fattlabs.com",
       "UseSandbox": false
     }
   }
   ```

3. **Authenticate to Azure**:

   ```bash
   # For local development
   az login

   # For production, use Managed Identity
   ```

### Running Locally

#### Option 1: Native .NET

```bash
cd src/StaxMcp.Api
dotnet run
```

#### Option 2: Docker (Recommended)

```bash
# Build the Docker image with ReadyToRun compilation for faster startup
docker build -t stax-mcp:latest .

# Run with Azure CLI authentication (recommended for local development)
# Requires: az login
docker run -p 8080:8080 \
  -e AzureKeyVault__VaultUri="https://stax-mcp-kv.vault.azure.net/" \
  -v $HOME/.azure:/root/.azure:ro \
  stax-mcp:latest
```

**Note**: This approach uses your Azure CLI authentication via volume mount. DefaultAzureCredential will automatically use your Azure CLI session, eliminating the need for service principal credentials.

The MCP server will be available at `http://localhost:8080/mcp/sse`

## 📚 Available Tools

### Payment & Transaction Tools

| Tool | Description | Parameters |
|------|-------------|------------|
| `get_transaction` | Retrieve transaction details | `transaction_id` |
| `list_transactions` | Query transactions with filters | `customer_id`, `status`, `from_date`, `to_date`, etc. |
| `get_payment_method` | Get payment method details | `payment_method_id` |
| `list_payment_methods` | List customer payment methods | `customer_id`, `include_deleted` |

### Invoice Tools

| Tool | Description | Parameters |
|------|-------------|------------|
| `get_invoice` | Retrieve invoice details | `invoice_id` |
| `list_invoices` | Query invoices with filters | `customer_id`, `status`, `is_overdue`, etc. |
| `get_invoice_status` | Quick invoice status check | `invoice_id` |

### Reporting Tools

| Tool | Description | Parameters |
|------|-------------|------------|
| `get_payment_summary` | Payment statistics and trends | `from_date`, `to_date`, `group_by` |
| `get_invoice_summary` | Invoice aging and AR metrics | `from_date`, `to_date`, `customer_id` |

## 🏗️ Architecture

```mermaid
graph TB
    Client[MCP Client<br/>AI Assistant/App]

    subgraph StaxMcp.Api["StaxMcp.Api<br/>(ASP.NET Core)"]
        Handler[MCP SSE Endpoint Handler<br/>• HTTP + SSE Transport<br/>• Health Checks]
    end

    subgraph StaxMcp.Tools["StaxMcp.Tools<br/>(MCP Tool Implementations)"]
        Payment[Payment Tools<br/>• GetTransaction<br/>• ListTransactions<br/>• GetPaymentMethod<br/>• ListPaymentMethods]
        Invoice[Invoice Tools<br/>• GetInvoice<br/>• ListInvoices<br/>• GetInvoiceStatus]
        Reports[Reports Tools<br/>• GetPaymentSummary<br/>• GetInvoiceSummary]
    end

    subgraph StaxMcp.Core["StaxMcp.Core<br/>(Business Logic)"]
        Service[StaxQueryService<br/>• Business Logic<br/>• FluentValidation]
    end

    subgraph StaxMcp.Infrastructure["StaxMcp.Infrastructure<br/>(External Dependencies)"]
        direction TB
        ApiClient[StaxApiClient<br/>HTTP Client + Polly]
        KeyVault[KeyVault Provider<br/>Secret Management]
        Resilience[Polly Policies<br/>• Retry<br/>• Circuit Breaker<br/>• Timeout]
        Telemetry[OpenTelemetry<br/>• Traces<br/>• Metrics<br/>• Logs]
        Cache[Response Cache<br/>In-Memory or Redis]
    end

    AzureKV[(Azure Key Vault<br/>Secrets Storage)]
    Redis[(Redis Cache<br/>Optional - Multi-Replica)]
    StaxAPI[Stax Payments API<br/>Read-Only Endpoints]

    Client -->|HTTP + SSE| Handler
    Handler --> Payment
    Handler --> Invoice
    Handler --> Reports
    Payment --> Service
    Invoice --> Service
    Reports --> Service
    Service --> Cache
    Service --> Telemetry
    Service --> ApiClient
    Cache -.->|Optional| Redis
    ApiClient --> Resilience
    ApiClient --> KeyVault
    ApiClient --> Telemetry
    KeyVault --> AzureKV
    Resilience --> StaxAPI

    style Client fill:#e1f5ff
    style StaxMcp.Api fill:#fff4e6
    style StaxMcp.Tools fill:#e8f5e9
    style StaxMcp.Core fill:#f3e5f5
    style StaxMcp.Infrastructure fill:#fce4ec
    style AzureKV fill:#e3f2fd
    style Redis fill:#ffe6e6
    style StaxAPI fill:#fff9c4
```

## 🛡️ Security

### Secrets Management

- **Azure Key Vault**: All API keys stored securely
- **Managed Identity**: Zero credentials in code/config for both Azure services and Redis
- **Passwordless Redis**: Managed identity authentication with RBAC access policies (no passwords)
- **Docker Secrets**: File-based secrets for local development (not environment variables)
- **DefaultAzureCredential**: Seamless auth across environments

### Environment Variables and Configuration

The application uses environment variables for configuration, following ASP.NET Core conventions where double underscores (`__`) in environment variable names map to colons (`:`) in configuration keys.

**Required Environment Variables (Azure Deployment)**:

| Environment Variable | Configuration Key | Description | Example |
|---------------------|-------------------|-------------|---------|
| `ASPNETCORE_ENVIRONMENT` | N/A | Runtime environment | `Development`, `Production` |
| `KeyVault__Url` | `KeyVault:Url` | Azure Key Vault endpoint URL | `https://kv-staxmcpdev.vault.azure.net/` |
| `Redis__ConnectionString` | `Redis:ConnectionString` | Redis connection string (SSL enabled) | `redis-name.redis.azure.net:10000,ssl=True,abortConnect=False` |
| `ApplicationInsights__ConnectionString` | `ApplicationInsights:ConnectionString` | Application Insights connection string | `InstrumentationKey=...` |

**Authentication Requirements**:

- **Key Vault Access**: Container App's managed identity must have **Key Vault Secrets User** role
- **Redis Access**: Container App's managed identity must have:
  - **Redis Cache Contributor** role (RBAC)
  - **Access policy assignment** with appropriate permissions (for Redis Enterprise with disabled access keys)

**Configuration Notes**:

- All configuration values are set automatically by the `deploy.ps1` script during Azure deployment
- The application uses DefaultAzureCredential for passwordless authentication to Azure services
- Redis connection uses managed identity (Entra ID) authentication when Azure Redis endpoints are detected
- Local development uses Docker secrets (file-based) instead of environment variables

### Rate Limiting Protection

The application includes comprehensive rate limiting to protect against API abuse:

**Configuration** (`appsettings.json`):

```json
{
  "RateLimiting": {
    "Enabled": true,
    "RequestsPerMinute": 90,
    "SegmentCount": 6,
    "RedisKeyPrefix": "ratelimit"
  }
}
```

**Features**:

- **Distributed enforcement**: Shared state across multiple replicas via Redis
- **Sliding window**: 6 segments of 15 seconds each for accurate rate limiting
- **Client identification**: Uses `X-Client-Id` header or falls back to IP address
- **Transparent headers**: All responses include rate limit status
- **Fail-open design**: Allows requests through on Redis failures to prevent service disruption

**Response Headers**:

```http
X-RateLimit-Limit: 90
X-RateLimit-Remaining: 45
X-RateLimit-Reset: 1696780800
```

**429 Too Many Requests Response**:

```json
{
  "error": "rate_limit_exceeded",
  "message": "Too many requests. Please try again later.",
  "limit": 90,
  "reset_at": "2025-10-08T15:30:00Z",
  "retry_after_seconds": 15
}
```

**Testing Rate Limits**:

```bash
# Send requests with custom client ID
curl -H "X-Client-Id: test-client-123" http://localhost:8080/mcp/sse

# Monitor rate limit headers
curl -i http://localhost:8080/health/ready | grep X-RateLimit
```

### Read-Only Design

- No payment processing capabilities
- No invoice creation/modification
- No data mutation operations
- Reduced attack surface

### Network Security

- HTTPS/TLS 1.2+ only
- Content Security Policy headers
- Rate limiting protection

## 💾 Caching Strategy

**Response Caching (ADR-004 - Accepted)**:

- **Distributed cache with Redis** for all environments (dev/staging/prod)
- Azure Cache for Redis Basic C0 (250MB, 256 connections)
- Shared with rate limiting - total cost $15/month
- Target: 60%+ cache hit rate, 50%+ API call reduction
- Configurable TTL per resource type (2-15 minutes)
- Cache key generation with query parameters

**Cache Expiration**:

- Transactions: 5 minutes
- Payment Methods: 15 minutes
- Invoices: 2 minutes
- Reports: 10 minutes

## 📊 Observability

### Health Check Endpoints

**Liveness** (`/health/live`):

- Basic application health
- No external dependencies checked
- Returns 200 if app is running

**Readiness** (`/health/ready`):

- Checks Azure Key Vault connectivity
- Checks Redis cache connectivity
- **Checks rate limiter Redis connectivity**
- Returns 200 only if all dependencies are healthy

**Example**:

```bash
# Check liveness
curl http://localhost:8080/health/live

# Check readiness with detailed status
curl http://localhost:8080/health/ready

# Expected response (healthy):
{
  "status": "Healthy",
  "totalDuration": "00:00:00.1234567",
  "entries": {
    "keyvault": {
      "status": "Healthy",
      "description": "Key Vault connection is healthy."
    },
    "redis": {
      "status": "Healthy",
      "description": "Redis connection is healthy."
    },
    "rate_limiter": {
      "status": "Healthy",
      "description": "Rate limiter Redis connection is healthy."
    }
  }
}
```

### OpenTelemetry Integration

**Traces**:

- End-to-end request tracing
- HTTP client instrumentation
- Custom activity sources per layer
- Distributed context propagation
- **Rate limiting spans**: Track rate limit checks and decisions

**Metrics**:

- Request/response latency (p50, p95, p99)
- Cache hit/miss rates
- API call volumes
- Error rates by type
- Circuit breaker state
- **Rate limit metrics**: Requests allowed/denied, reset times

**Logs**:

- Structured logging with correlation IDs
- Sensitive data redaction
- Log levels by environment
- **Rate limit events**: Client limit exceeded, Redis failures

### Supported Exporters

- **OTLP** (OpenTelemetry Protocol)
- **Azure Monitor** / Application Insights
- **Console** (development)
- **Jaeger** (optional)
- **Prometheus** (metrics)

## 🔄 Resilience

### Polly Policies

**Retry Policy**:

- Exponential backoff
- Handles transient failures (500s, 503s)
- Respects 429 rate limit responses
- Configurable max attempts

**Circuit Breaker**:

- Prevents cascading failures
- Automatic recovery testing
- Half-open state for gradual recovery
- Optimized thresholds for read operations

**Timeout Policy**:

- Request-level timeouts
- Prevents hanging operations
- Configurable per endpoint type

**Rate Limiting (ADR-001 - Accepted)** - ✅ **Implemented**:

- **Redis-based distributed rate limiting** for accurate enforcement across replicas
- 90 requests/minute (90% of Stax limit) - configurable
- Azure Cache for Redis Basic C0 (shared with caching)
- **Sliding window algorithm** with 6 segments (15-second windows)
- Connection pooling: Min 5, Max 50 connections
- Request queuing with circuit breaker failover
- **Graceful degradation** (fail-open during Redis outage)
- **Automatic HTTP headers**:
  - `X-RateLimit-Limit`: Maximum requests per window
  - `X-RateLimit-Remaining`: Requests remaining in window
  - `X-RateLimit-Reset`: Unix timestamp of window reset
  - `Retry-After`: Seconds to wait (on 429 responses)
- **Client identification**: X-Client-Id header or IP address fallback
- **Health monitoring**: Redis connectivity check at `/health/ready`

## ⚡ Performance Targets

**Container Performance**:

- Cold start time: < 5 seconds
- Container image size: < 150MB
- ReadyToRun (R2R) compilation for faster startup
- Multi-stage Docker build for optimization

**Runtime Performance**:

- P95 latency < 1s (cached queries)
- P95 latency < 2s (non-cached queries)
- Cache hit rate > 60%
- Memory usage < 512MB per replica
- DefaultAzureCredential initialization < 30 seconds

**API Compliance**:

- Zero HTTP 429 errors (rate limit compliance)
- 99.9% uptime (excluding Stax API outages)
- OpenTelemetry overhead < 5% of request latency

## 🧪 Testing

```bash
# Run all tests
dotnet test

# Run unit tests only
dotnet test --filter Category=Unit

# Run integration tests
dotnet test --filter Category=Integration

# With coverage
dotnet test /p:CollectCoverage=true /p:CoverletOutputFormat=opencover
```

## 🚢 Deployment

### Infrastructure Overview

Complete infrastructure setup guides and automation are available in the [`infrastructure/`](infrastructure/) directory:

- **[Infrastructure README](infrastructure/README.md)**: Complete setup guide with architecture diagrams
- **[Azure ARM Templates](infrastructure/azure/)**: Production-ready Azure deployment with passwordless authentication
- **[Docker Compose](infrastructure/docker/)**: Local development with Docker secrets
- **[Kubernetes Manifests](infrastructure/kubernetes/)**: Alternative deployment with RBAC and auto-scaling
- **[Deployment Scripts](infrastructure/)**: PowerShell automation with health validation

### Infrastructure as Code (ARM Templates)

**Recommended Approach**: Use ARM templates for repeatable, version-controlled Azure infrastructure deployment.

**Key Features**:

- Complete Azure resource provisioning (Container Apps, Redis, Key Vault, ACR, Application Insights)
- Passwordless authentication via managed identity for all services
- Automated RBAC role assignments
- Health check validation
- Environment-specific parameters (dev/staging/prod)

**Key Features**:

- Environment isolation (dev/staging/prod)
- Single resource group per environment
- Reusable modules for Container Apps, Key Vault, ACR, and Monitoring
- Remote state management with Azure Storage
- CI/CD integration with GitHub Actions

**Quick Start**:

```powershell
# Deploy to Azure using ARM templates
cd infrastructure/azure

# Review and customize parameters
# Edit parameters.json with your environment settings

# Deploy with PowerShell script
.\deploy.ps1 -Environment dev -Location "East US 2"

# Or deploy directly with Azure CLI
az deployment group create \
  --resource-group rg-stax-mcp-dev \
  --template-file template.json \
  --parameters parameters.json
```

  --parameters parameters.json\n```\n\n**What Gets Deployed**:\n\n- Azure Container Apps with auto-scaling (1-10 replicas)\n- Azure Cache for Redis with passwordless authentication (managed identity)\n- Azure Key Vault with RBAC policies\n- Azure Container Registry with managed identity access\n- Application Insights and Log Analytics\n- Automated health check validation

See the [Infrastructure README](infrastructure/README.md) for detailed setup instructions, architecture diagrams, and troubleshooting guides.

### Azure Container Apps (Recommended)

**Why Container Apps?**

- Built-in managed identity support
- Auto-scaling based on HTTP traffic
- Pay only for what you use (scale-to-zero)
- Simpler than AKS, more flexible than App Service
- Native Docker support

#### Step 1: Build and push Docker image

```bash
# Login to Azure Container Registry
az acr login --name yourregistry

# Build and tag image
docker build -t yourregistry.azurecr.io/stax-mcp:latest .

# Push to ACR
docker push yourregistry.azurecr.io/stax-mcp:latest
```

#### Step 2: Create Container Apps environment

```bash
# Create resource group
az group create --name rg-stax-mcp --location eastus

# Create Container Apps environment
az containerapp env create \
  --name env-stax-mcp \
  --resource-group rg-stax-mcp \
  --location eastus
```

#### Step 3: Deploy container app

```bash
# Create container app with managed identity
az containerapp create \
  --name stax-mcp \
  --resource-group rg-stax-mcp \
  --environment env-stax-mcp \
  --image yourregistry.azurecr.io/stax-mcp:latest \
  --target-port 8080 \
  --ingress external \
  --min-replicas 1 \
  --max-replicas 10 \
  --system-assigned \
  --registry-server yourregistry.azurecr.io \
  --registry-identity system \
  --env-vars "AzureKeyVault__VaultUri=https://stax-mcp-kv.vault.azure.net/" \
  --cpu 0.5 \
  --memory 1Gi

# Note: Health checks configured via Container Apps native probes (ADR-005 - Accepted)
# Benefits: Zero dependencies, smaller image (~8MB saved), reduced attack surface
# Health endpoints: /health/live (liveness), /health/ready (Key Vault + Redis checks)
```

#### Step 4: Grant Key Vault and Redis Access

```bash
# Get the managed identity principal ID
IDENTITY=$(az containerapp show \
  --name stax-mcp \
  --resource-group rg-stax-mcp \
  --query identity.principalId -o tsv)

# Grant Key Vault secret access
az keyvault set-policy \
  --name stax-mcp-kv \
  --object-id $IDENTITY \
  --secret-permissions get list

# Grant Redis Data Contributor access (passwordless authentication)
az redis access-policy-assignment create \
  --name redis-contributor \
  --resource-group rg-stax-mcp \
  --redis-cache-name stax-mcp-redis \
  --access-policy-name "Data Contributor" \
  --object-id $IDENTITY \
  --object-id-alias servicePrincipalId
```

#### Step 5: Verify deployment

```bash
# Get the application URL
az containerapp show \
  --name stax-mcp \
  --resource-group rg-stax-mcp \
  --query properties.configuration.ingress.fqdn -o tsv

# Test the endpoint
curl https://<your-app-url>/mcp/sse
```

### Azure Kubernetes Service (AKS)

**For advanced scenarios requiring:**

- Complex multi-service orchestration
- Custom networking requirements
- Advanced deployment strategies

See [AKS Deployment Guide](docs/DEPLOYMENT_AKS.md) for detailed instructions.

### Azure App Service (Alternative)

**For teams preferring non-containerized deployment:**

```bash
# Create App Service
az webapp create --name stax-mcp --resource-group rg-stax-mcp --plan plan-stax-mcp

# Enable Managed Identity
az webapp identity assign --name stax-mcp --resource-group rg-stax-mcp

# Grant Key Vault access
IDENTITY=$(az webapp show --name stax-mcp --resource-group rg-stax-mcp --query identity.principalId -o tsv)
az keyvault set-policy --name stax-mcp-kv --object-id $IDENTITY --secret-permissions get list

# Deploy
dotnet publish -c Release -o ./publish
cd publish && zip -r ../publish.zip . && cd ..
az webapp deploy --resource-group rg-stax-mcp --name stax-mcp --src-path ./publish.zip
```

## 🔬 Development Phases

**Phase 0: Technical Validation** (Sprint 0 - 1 week) - ✅ **100% Complete**

Critical decisions validated and formalized:

- ✅ **MCP SDK**: ModelContextProtocol.AspNetCore v0.4.0-preview.1 (ADR-002 - Accepted)
- ✅ **Rate Limiting**: Redis-based distributed, $15/month (ADR-001 - Accepted) - ✅ **Implemented**
- ✅ **Caching**: Redis distributed cache, shared infrastructure (ADR-004 - Accepted)
- ✅ **Health Checks**: Native Container Apps probes, zero dependencies (ADR-005 - Accepted)
- ✅ **Passwordless Redis**: Managed identity with RBAC access policies (ADR-006 - Accepted) - ✅ **Implemented**
- ✅ **Docker Health Checks**: Orchestrator-level HTTP probes for Chiseled Ubuntu (ADR-007 - Accepted)
- ✅ **Infrastructure as Code**: Complete ARM templates, Kubernetes manifests, Docker Compose
- ✅ **Deployment Automation**: PowerShell scripts with health validation
- ✅ **Stax API**: Authentication and pagination mechanism validated
- ✅ **Container Performance**: Baseline established (cold start < 5s, image < 150MB)
- ✅ **DefaultAzureCredential**: Timeout and retry behavior validated
- 📋 **ADR-003**: Container Performance Optimization (Planned for Phase 1 Week 1)

**Week 1 Day 6-7** - ✅ **90% Complete**:

- ✅ Stax API Client with bearer token authentication
- ✅ HTTP resilience (Polly retry, circuit breaker, timeout)
- ✅ MCP SDK integration and GetTransaction tool
- ✅ Unit tests: 16/16 passing (GetTransactionTool, KeyVaultSecretProvider)
- ✅ **Rate limiting implementation**: Redis sliding window, 7 files created
- ✅ Health checks: Key Vault, Redis, Rate Limiter
- ⏳ Documentation: 90% complete (this update)

See [Development Phases (Section 14)](IMPLEMENTATION_PLAN.md#14-development-phases) for complete roadmap.

## 📖 Documentation

- **[Implementation Plan](IMPLEMENTATION_PLAN.md)**: Detailed technical plan
- **[API Reference](docs/API_REFERENCE.md)**: Tool documentation
- **[Configuration Guide](docs/CONFIGURATION.md)**: Setup instructions
- **[Architecture Decision Records](docs/phase0/adrs/)**: Phase 0 design decisions (all accepted)
  - ✅ **ADR-001**: Rate Limiting Approach - Redis-based distributed
  - ✅ **ADR-002**: MCP SDK Selection - ModelContextProtocol.AspNetCore
  - ✅ **ADR-004**: Distributed Caching Strategy - Redis distributed cache
  - ✅ **ADR-005**: Health Check Strategy - Native Container Apps probes
  - ✅ **ADR-006**: Passwordless Redis Authentication - Managed identity with RBAC
  - ✅ **ADR-007**: Docker Health Check Strategy - Orchestrator-level HTTP probes
  - 📋 **ADR-003**: Container Performance Optimization - Planned for Phase 1 Week 1

## 🤝 Contributing

Contributions are welcome! Please read our [Contributing Guide](CONTRIBUTING.md) for details on our code of conduct and the process for submitting pull requests.

## 📝 License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## 🔗 Resources

- [Stax Payments API Documentation](https://api-docs.staxpayments.com/)
- [Model Context Protocol](https://modelcontextprotocol.io/)
- [Azure Key Vault Documentation](https://learn.microsoft.com/azure/key-vault/)
- [OpenTelemetry .NET](https://opentelemetry.io/docs/instrumentation/net/)
- [Polly Documentation](https://www.pollydocs.org/)

## 💬 Support

For issues, questions, or contributions:

- **Issues**: [GitHub Issues](https://github.com/jasonlachance/stax-mcp/issues)
- **Discussions**: [GitHub Discussions](https://github.com/jasonlachance/stax-mcp/discussions)

---

Built with ❤️ using C# and .NET
