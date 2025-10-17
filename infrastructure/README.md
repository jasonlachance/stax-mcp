# Infrastructure Setup Guide

## Overview

This directory contains the complete infrastructure configuration for deploying the StaxMcp API to Azure using modern containerization and Infrastructure as Code (IaC) practices.

## Architecture

### Production Environment (Azure)

- **Azure Container Apps**: Serverless container orchestration
- **Azure Container Registry**: Private container image storage
- **Azure Managed Redis**: Enterprise-grade distributed caching (RedisJSON, clustering)
- **Azure Key Vault**: Secure secrets and configuration management
- **Application Insights**: Application performance monitoring and logging
- **Azure Log Analytics**: Centralized log aggregation

```mermaid
graph TB
    subgraph "External Access"
        Client[Client Applications]
    end

    subgraph "Azure Container Apps"
        Ingress[HTTPS Ingress<br/>Auto-scale: 1-10 instances]
        API1[StaxMcp API<br/>Container 1]
        API2[StaxMcp API<br/>Container 2]
        APIn[StaxMcp API<br/>Container N]

        Ingress --> API1
        Ingress --> API2
        Ingress -.-> APIn
    end

    subgraph "Data & Cache Layer"
        Redis[(Azure Managed Redis<br/>Enterprise E10<br/>13GB, SSL/TLS)]
    end

    subgraph "Security & Secrets"
        KeyVault[Azure Key Vault<br/>Managed Identity RBAC]
    end

    subgraph "Container Registry"
        ACR[Azure Container Registry<br/>Private Images]
    end

    subgraph "Observability"
        AppInsights[Application Insights<br/>Metrics & Traces]
        LogAnalytics[Log Analytics<br/>Centralized Logs]
    end

    Client -->|HTTPS| Ingress

    API1 -->|Cache Read/Write| Redis
    API2 -->|Cache Read/Write| Redis
    APIn -.->|Cache Read/Write| Redis

    API1 -->|Get Secrets| KeyVault
    API2 -->|Get Secrets| KeyVault
    APIn -.->|Get Secrets| KeyVault

    API1 -->|Telemetry| AppInsights
    API2 -->|Telemetry| AppInsights
    APIn -.->|Telemetry| AppInsights

    API1 -->|Logs| LogAnalytics
    API2 -->|Logs| LogAnalytics
    APIn -.->|Logs| LogAnalytics

    Ingress -->|Pull Images| ACR

    AppInsights -.->|Query| LogAnalytics

    style Client fill:#e1f5ff
    style Ingress fill:#ffeb99
    style API1 fill:#d4f1d4
    style API2 fill:#d4f1d4
    style APIn fill:#d4f1d4
    style Redis fill:#ffe6e6
    style KeyVault fill:#f0e6ff
    style ACR fill:#e6f3ff
    style AppInsights fill:#fff0e6
    style LogAnalytics fill:#fff0e6
```

### Local Development

- **Docker Compose**: Multi-service local development environment
- **Docker Secrets**: Secure file-based credential management
- **Redis**: Local caching for development and testing
- **HTTP Health Probes**: Orchestrator-level health monitoring (production-aligned)

## Directory Structure

```mermaid
graph TD
    Root["infrastructure/"]

    Root --> Azure["azure/"]
    Root --> Docker["docker/"]

    Azure --> Template["template.json<br/><i>ARM template for complete Azure infrastructure</i>"]
    Azure --> Params["parameters.json<br/><i>Deployment parameters</i>"]
    Azure --> Deploy["deploy.ps1<br/><i>PowerShell deployment script</i>"]

    Docker --> Compose["docker-compose.yml<br/><i>Local development environment</i>"]

    style Root fill:#e1f5ff,stroke:#01579b,stroke-width:2px
    style Azure fill:#0078d4,stroke:#004578,stroke-width:2px,color:#fff
    style Docker fill:#2496ed,stroke:#1a73e8,stroke-width:2px,color:#fff
```

## Deployment Guide

### Prerequisites

1. **Azure CLI** (version 2.50.0 or later)

   ```powershell
   # Install Azure CLI
   winget install Microsoft.AzureCLI

   # Login to Azure
   az login
   ```

2. **Docker Desktop** (for local development)

   - Download from: [Docker Desktop](https://www.docker.com/products/docker-desktop)

3. **PowerShell** (version 7.0 or later recommended)

### Azure Deployment

#### 1. Configure Parameters

Edit `azure/parameters.json` to customize your deployment:

```json
{
  "appName": "your-app-name",
  "location": "West US 3",
  "environment": "prod",
  "containerImageTag": "latest"
}
```

#### 2. Deploy Infrastructure

```powershell
# Navigate to infrastructure directory
cd infrastructure/azure

# Run deployment script
.\deploy.ps1 -ResourceGroupName "stax-mcp-rg" -Location "westus3"
```

The deployment script will:

- Create Azure resource group
- Deploy ARM template with all resources
- Configure container app with managed identity
- Set up monitoring and logging
- Output connection strings and endpoints

#### 3. Configure GitHub Actions (CI/CD)

Set up the following secrets in your GitHub repository:

1. **AZURE_CREDENTIALS**: Service principal for deployment

   ```powershell
   # Create service principal
   az ad sp create-for-rbac --name "stax-mcp-deploy" --role contributor --scopes /subscriptions/{subscription-id}/resourceGroups/{resource-group-name} --sdk-auth
   ```

2. **Repository Variables** (Production):

   - `AZURE_RESOURCE_GROUP`: Resource group name
   - `AZURE_CONTAINER_APP_NAME`: Container app name
   - `AZURE_CONTAINER_REGISTRY_NAME`: Container registry name
   - `APP_NAME`: Application name (matches appName parameter)

3. **Repository Variables** (Staging - for develop branch):

   - `AZURE_STAGING_RESOURCE_GROUP`: Staging resource group name
   - `AZURE_STAGING_CONTAINER_APP_NAME`: Staging container app name

**Note**: The same Container Registry and App Name are used for both environments.

### Local Development Setup

#### 1. Configure Docker Secrets (First Time Only)

```powershell
# Navigate to docker directory
cd infrastructure/docker

# Create secret files (see docker/README.md for details)
"your-stax-api-key" | Out-File -FilePath secrets/stax_api_key.txt -NoNewline -Encoding ASCII
"your-app-insights-connection" | Out-File -FilePath secrets/app_insights_connection_string.txt -NoNewline -Encoding ASCII
```

**Security Note**: Secrets are stored as files (Docker secrets pattern) for enhanced security:

- ✅ Not visible in process listings or `docker inspect`
- ✅ Not logged to stdout/stderr
- ✅ Compatible with Kubernetes production pattern
- ✅ Excluded from source control

See [docker/README.md](docker/README.md) for comprehensive setup instructions and troubleshooting.

#### 2. Start Development Environment

```powershell
# Navigate to docker directory
cd infrastructure/docker

# Start all services
docker-compose up -d

# View logs
docker-compose logs -f stax-mcp-api
```

#### 3. Available Services

- **API**: [http://localhost:8080](http://localhost:8080)
  - Health Check: [http://localhost:8080/health](http://localhost:8080/health)
  - Swagger UI: [http://localhost:8080/swagger](http://localhost:8080/swagger)
- **Redis**: localhost:6379
- **Redis Insight**: [http://localhost:8001](http://localhost:8001) (Redis management UI)

#### 4. Stop Environment

```powershell
docker-compose down
```

## Security Considerations

### Azure Security Features

- **Managed Identity**: Container app uses system-assigned managed identity
- **Key Vault**: Secrets stored in Azure Key Vault with RBAC access
- **Network Security**: Container apps deployed with ingress restrictions
- **Redis Security**: **Passwordless authentication using managed identity** (✅ **Implemented**)
  - Zero passwords in configuration or deployment
  - Redis access controlled via RBAC access policy assignments
  - Automatic token management by Microsoft.Azure.StackExchangeRedis SDK
  - SSL/TLS encrypted connections (TLS 1.2 minimum)
  - **Production Recommendation**: Configure VNet integration and private endpoints for enhanced network isolation
- **TLS**: Automatic HTTPS termination with Azure-managed certificates

### Container Security

- **Base Image**: Microsoft Chiseled Ubuntu for minimal attack surface
  - **Note**: Chiseled images do not include shell, curl, or wget. Health checks are performed by the orchestrator using HTTP probes at the platform level.
  - **Local Development**: Docker Compose relies on orchestrator-level health checks (production-aligned)
  - **Debugging**: Use Azure Portal console access or `kubectl exec` for troubleshooting
- **Non-root User**: Application runs as non-privileged user (app:app)
- **Read-only Filesystem**: Container filesystem mounted as read-only
- **Health Checks**: HTTP-based probes (startup, liveness, readiness) configured at orchestrator level
- **Secret Management** (✅ **Implemented**):
  - **Production**: Managed identity for passwordless Redis authentication
  - **Local Development**: Docker secrets (file-based, not environment variables)
  - **Application Code**: Supports both file-based secrets (`*File` configuration properties) and Key Vault
  - **Zero passwords**: No credentials in environment variables or configuration files### CI/CD Security

- **Vulnerability Scanning**: Trivy scanner integrated in build pipeline
- **SARIF Integration**: Security findings uploaded to GitHub Security tab
- **Minimal Permissions**: GitHub Actions use least-privilege access
- **Environment Protection**: Production deployment requires manual approval

## Monitoring and Observability

### Application Insights

- **Performance Monitoring**: Request/response times, dependency tracking
- **Custom Metrics**: Business metrics and KPIs
- **Distributed Tracing**: End-to-end request correlation
- **Alerts**: Automated alerts for performance degradation

### Log Analytics

- **Centralized Logging**: All application and infrastructure logs
- **Kusto Queries**: Advanced log analysis and alerting
- **Dashboard Integration**: Custom dashboards for operational metrics

### Health Checks

- **Liveness Probe**: `/health/live` - Container restart trigger
- **Readiness Probe**: `/health/ready` - Traffic routing control
- **Startup Probe**: `/health/startup` - Application initialization

## Scaling and Performance

### Auto-scaling Configuration

- **CPU-based Scaling**: Scale on 70% CPU utilization
- **Memory-based Scaling**: Scale on 80% memory utilization
- **Min/Max Replicas**: 1 minimum, 10 maximum instances
- **Managed Redis**: Enterprise B0 SKU (0.5 capacity) with RedisJSON support
  - Cost-optimized configuration for development and staging environments
  - Upgrade to B1 or higher for production workloads requiring higher throughput

### Performance Optimizations

- **ReadyToRun Images**: Pre-compiled for faster startup
- **Connection Pooling**: Optimized database and Redis connections
- **Caching Strategy**: Multi-level caching with Redis
- **Compression**: Response compression enabled

## Troubleshooting

### Common Issues

1. **Deployment Failures**

   ```powershell
   # Check deployment status
   az deployment group show --resource-group stax-mcp-rg --name stax-mcp-infrastructure

   # View deployment logs
   az monitor activity-log list --resource-group stax-mcp-rg
   ```

2. **Container App Issues**

   ```powershell
   # View container logs
   az containerapp logs show --name stax-mcp-app --resource-group stax-mcp-rg

   # Check app status
   az containerapp show --name stax-mcp-app --resource-group stax-mcp-rg
   ```

3. **Local Development**

   ```bash
   # Rebuild containers
   docker-compose build --no-cache

   # Reset volumes
   docker-compose down -v && docker-compose up -d
   ```

### Monitoring Queries

Key Log Analytics (KQL) queries for troubleshooting:

```kusto
// Application errors
ContainerAppConsoleLogs_CL
| where Log_s contains "ERROR"
| order by TimeGenerated desc

// Performance issues
requests
| where duration > 5000
| summarize count() by bin(timestamp, 5m)

// Health check failures
ContainerAppConsoleLogs_CL
| where Log_s contains "health"
| where Log_s contains "unhealthy"
```

## Cost Optimization

### Azure Resource Costs

- **Container Apps**: Pay-per-use consumption billing
- **Managed Redis**: Enterprise E10 tier with clustering, RedisJSON module, and high availability
- **Key Vault**: Operations-based pricing
- **Application Insights**: Data volume-based pricing with sampling
- **Data Transfer**: Azure egress charges apply for outbound data transfer (first 100 GB/month free, then tiered pricing)

**Note**: Cost estimates in documentation may not include data transfer costs, which vary based on usage patterns.

### Current Configuration

⚠️ **IMPORTANT**: Azure Managed Redis Balanced tier SKUs are not yet supported in ARM templates. The Redis instance must be created manually via the Azure Portal.

**See [azure/REDIS-MANUAL-SETUP.md](azure/REDIS-MANUAL-SETUP.md) for complete setup instructions.**

Target configuration:

- **Redis Balanced SKU**: B0 with 0.5 GB capacity (~$8-12/month)
  - Suitable for development and staging environments
  - For production workloads, consider upgrading to B1 or higher tiers for better performance and capacity
  - RedisJSON module enabled for advanced caching scenarios

Once Azure adds ARM template support for Balanced tier SKUs, this manual configuration should be migrated to Infrastructure-as-Code.

### Recommendations

- Use Azure Reservations for predictable workloads
- Implement proper auto-scaling to avoid over-provisioning
- Monitor and optimize data retention policies
- Use Azure Cost Management for budget alerts
- Evaluate Redis tier based on environment needs (B0 for dev/staging, higher tiers for production)

## Support and Maintenance

### Updates and Patches

- **Base Images**: Regularly update container base images
- **Dependencies**: Monitor for security updates
- **ARM Templates**: Version control infrastructure changes
- **Backup Strategy**: Key Vault backup and Redis persistence

### Documentation

- Keep deployment parameters up to date
- Document custom configurations and changes
- Maintain operational runbooks
- Update contact information for alerts
