# Docker Local Development Setup

## Overview

This directory contains Docker Compose configuration for running the StaxMcp API locally with all required dependencies.

## Security: Docker Secrets

This setup uses **Docker secrets** for secure credential management in local development. Secrets are mounted as files in `/run/secrets/` inside containers, making them:

- **Not visible in process listings** (unlike environment variables)
- **Not logged to stdout/stderr**
- **Compatible with Kubernetes** (same pattern for production)
- **Excluded from source control** (via `.gitignore`)

## Quick Start

### 1. Create Secret Files

```powershell
# Navigate to docker directory
cd infrastructure/docker

# Create secrets directory (already exists with .gitkeep)
# mkdir secrets  # Already created

# Create Stax API key secret
"your-stax-readonly-api-key-here" | Out-File -FilePath secrets/stax_api_key.txt -NoNewline -Encoding ASCII

# Create Application Insights connection string secret
"InstrumentationKey=your-key-here;IngestionEndpoint=https://..." | Out-File -FilePath secrets/app_insights_connection_string.txt -NoNewline -Encoding ASCII
```

**Important**: Use `-NoNewline` to avoid trailing newlines that can cause authentication failures.

### 2. Start Services

```powershell
# Start all services
docker-compose up -d

# View logs
docker-compose logs -f stax-mcp-api

# View all service logs
docker-compose logs -f
```

### 3. Verify Health

```powershell
# Check API health
Invoke-RestMethod -Uri http://localhost:8080/health/live

# Check Swagger UI
Start-Process http://localhost:8080/swagger
```

## Available Services

| Service | Port | Description | Health Check |
|---------|------|-------------|--------------|
| **stax-mcp-api** | 8080 | Main API | <http://localhost:8080/health/live> |
| **redis** | 6379 | Cache | `redis-cli ping` |
| **redis-insight** | 8001 | Redis UI (dev-tools profile) | <http://localhost:8001> |

## Service Configuration

### stax-mcp-api

- **Base Image**: Custom multi-stage Dockerfile with Chiseled Ubuntu
- **Secrets**:
  - `/run/secrets/stax_api_key` - Stax API key (read-only)
  - `/run/secrets/app_insights_connection_string` - App Insights connection
- **Volumes**:
  - `../../logs:/app/logs` - Application logs
- **Health Check**: Handled by orchestrator (Container Apps/Kubernetes use HTTP probes)

### redis

- **Image**: redis:7-alpine
- **Persistence**: Enabled with `--appendonly yes`
- **Memory**: Limited to 256MB with `allkeys-lru` eviction policy
- **Volume**: `redis_data` for persistent storage

### redis-insight (Optional)

Redis management UI for development debugging.

```powershell
# Start with dev tools
docker-compose --profile dev-tools up -d

# Access Redis Insight
Start-Process http://localhost:8001
```

## Secret File Format

### stax_api_key.txt

```text
sk_live_1234567890abcdefghijklmnopqrstuvwxyz
```

**No newlines, no extra spaces.**

### app_insights_connection_string.txt

```text
InstrumentationKey=12345678-1234-1234-1234-123456789012;IngestionEndpoint=https://eastus2-3.in.applicationinsights.azure.com/;LiveEndpoint=https://eastus2.livediagnostics.monitor.azure.com/
```

**Single line, no newlines.**

## Troubleshooting

### Secret File Issues

**Problem**: Authentication failures with "invalid API key"

**Solution**: Verify no trailing newlines or spaces

```powershell
# Check file contents (PowerShell)
Get-Content secrets/stax_api_key.txt | Format-Hex

# Recreate without newlines
"your-key-here" | Out-File -FilePath secrets/stax_api_key.txt -NoNewline -Encoding ASCII
```

### Container Won''t Start

**Problem**: "secret not found" error

**Solution**: Ensure secret files exist with correct names

```powershell
# List secret files
Get-ChildItem secrets/

# Expected output:
# stax_api_key.txt
# app_insights_connection_string.txt
```

### Redis Connection Issues

**Problem**: "Redis connection failed"

**Solution**: Check Redis service health

```powershell
# Check Redis health
docker-compose ps redis

# View Redis logs
docker-compose logs redis

# Test Redis connection
docker-compose exec redis redis-cli ping
# Expected: PONG
```

### Health Check Notes

**Note**: The `docker-compose.yml` does **not** include a health check for the API service because:

1. **Chiseled Ubuntu** base images do not include `curl`, `wget`, or shell utilities
2. **Production alignment** - Container Apps and Kubernetes use **HTTP probes** at the orchestrator level
3. **Consistency** - Same health check mechanism in local and production environments

If you need local health monitoring, use external monitoring:

```powershell
# PowerShell health check script
while ($true) {
    try {
        $response = Invoke-RestMethod -Uri http://localhost:8080/health/live -TimeoutSec 5
        Write-Host " API healthy: $($response | ConvertTo-Json -Compress)" -ForegroundColor Green
    } catch {
        Write-Host " API unhealthy: $_" -ForegroundColor Red
    }
    Start-Sleep -Seconds 30
}
```

## Stopping Services

```powershell
# Stop services (preserves volumes)
docker-compose down

# Stop and remove volumes
docker-compose down -v

# Remove all containers, volumes, and networks
docker-compose down -v --remove-orphans
```

## Rebuilding Containers

```powershell
# Rebuild without cache
docker-compose build --no-cache

# Rebuild and restart
docker-compose up -d --build
```

## Security Best Practices

### DO

- Store secrets in `secrets/` directory (excluded from git)
- Use `-NoNewline` when creating secret files
- Regularly rotate API keys and update secret files
- Use least-privilege API keys (read-only for Stax API)
- Review secret file permissions (`chmod 600` on Linux/macOS)

### DON''T

- Commit secret files to source control (`.gitignore` prevents this)
- Use environment variables for secrets (visible in `docker inspect`)
- Share secret files via email, Slack, or unsecured channels
- Use production credentials in local development
- Hardcode secrets in configuration files

## Migration from Environment Variables

If you have existing `docker-compose.override.yml` using environment variables:

**Old approach (insecure)**:

```yaml
environment:
  - StaxApi__ApiKey=sk_live_1234...
```

**New approach (secure)**:

```yaml
environment:
  - StaxApi__ApiKeyFile=/run/secrets/stax_api_key
secrets:
  - stax_api_key
```

## References

- [Docker Secrets Documentation](https://docs.docker.com/compose/use-secrets/)
- [Chiseled Ubuntu Containers](https://devblogs.microsoft.com/dotnet/dotnet-6-is-now-in-ubuntu-2204/#chiseled-ubuntu-containers)
- [Azure Container Apps Health Probes](https://learn.microsoft.com/azure/container-apps/health-probes)
- [Redis Configuration](https://redis.io/docs/management/config/)
