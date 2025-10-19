# Deploy.ps1 Usage Guide

## Quick Start

```powershell
# Full deployment (recommended for first run)
.\deploy.ps1

# Specify environment and location
.\deploy.ps1 -Environment prod -Location "East US"
```

## Parameters

### Required Parameters

None - all parameters have sensible defaults.

### Optional Parameters

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `Environment` | string | `"dev"` | Environment name (dev, staging, prod) |
| `Location` | string | `"West US 3"` | Azure region for deployment |
| `ContainerImageTag` | string | `"latest"` | Docker image tag to deploy |
| `ResourceGroupName` | string | `"rg-stax-mcp-{Environment}"` | Name of Azure resource group |
| `MaxRetries` | int | `3` | Maximum retry attempts for operations |
| `RetryDelaySeconds` | int | `30` | Delay between retry attempts |

### Flags

| Flag | Description |
|------|-------------|
| `-InfrastructureOnly` | Deploy only infrastructure resources (ACR, Key Vault, etc.) |
| `-SkipImageBuild` | Skip building/pushing container image (use existing) |
| `-AppOnly` | Deploy/update only the Container App |
| `-RbacOnly` | Configure only RBAC permissions |

## Common Scenarios

### Scenario 1: First-Time Deployment

```powershell
# Deploy everything to dev environment
.\deploy.ps1 -Environment dev
```

### Scenario 2: Update Application Code

```powershell
# Build new image and update the running app
.\deploy.ps1
```

### Scenario 3: Infrastructure Changes Only

```powershell
# Update infrastructure without rebuilding app
.\deploy.ps1 -InfrastructureOnly
```

### Scenario 4: Quick Update (No Image Build)

```powershell
# Update configuration without rebuilding container image
.\deploy.ps1 -SkipImageBuild
```

### Scenario 5: Fix RBAC Issues

```powershell
# Re-configure permissions only
.\deploy.ps1 -RbacOnly
```

### Scenario 6: Production Deployment

```powershell
# Deploy to production with custom tag
.\\deploy.ps1 -ContainerImageTag "v1.2.3"
```

### Combination Flags

```powershell
# Update app with existing image
```

### Scenario 7: Increase Retry Resilience

```powershell
# More retries for unstable network
.\\deploy.ps1 -MaxRetries 5 -RetryDelaySeconds 60
```

### "Secret not found in Key Vault"

```powershell
# Create the required secret
```

## Verifying Successful Deployment

After deployment completes, verify the application is running correctly:

### Check Container App Status

```powershell
az containerapp show --name stax-mcp-dev-app --resource-group rg-stax-mcp-dev \\
  --query "{fqdn:properties.configuration.ingress.fqdn, image:properties.template.containers[0].image, provisioningState:properties.provisioningState, managedIdentity:identity.principalId}" \
  --output json
```

Expected output:

```json
{
  "fqdn": "stax-mcp-dev-app.jollytree-6515512d.westus3.azurecontainerapps.io",
  "image": "acrstaxmcpdev.azurecr.io/stax-mcp:latest",
  "managedIdentity": "f26f5639-33ed-45b9-ac36-be8030a4fada",
  "provisioningState": "Succeeded"
}
```

### Test Health Endpoint

```powershell
$fqdn = (az containerapp show --name stax-mcp-dev-app --resource-group rg-stax-mcp-dev --query "properties.configuration.ingress.fqdn" -o tsv)
Invoke-WebRequest -Uri "https://$fqdn/health" -UseBasicParsing
```

Expected response: `Healthy`

### Verify Key Vault Secret

```powershell
az keyvault secret show --vault-name kv-staxmcpdev --name stax-readonly-api-key --query "name" -o tsv
```

Expected output: `stax-readonly-api-key`

### View Application Logs

```powershell
az containerapp logs show --name stax-mcp-dev-app --resource-group rg-stax-mcp-dev --tail 50 --follow
```

---

## Deployment Phases

The script executes in this order:

1. **Prerequisites Check**
   - Azure CLI availability
   - Azure login status
   - Resource group creation/verification

2. **Infrastructure Deployment** (skipped with `-AppOnly` or `-RbacOnly`)
   - Container Registry (ACR)
   - Key Vault
   - Log Analytics Workspace
   - Application Insights
   - Container App Environment
   - Redis Cache

3. **Build & Push** (skipped with `-SkipImageBuild` or `-RbacOnly`)
   - Build container image on Azure ACR
   - Push to registry with specified tag
   - Verify image exists

4. **Application Deployment** (skipped with `-RbacOnly`)
   - Deploy Container App with init container
   - Configure ingress and scaling
   - Verify app exists

5. **RBAC Configuration**
   - Wait for managed identity propagation
   - Assign ACR Pull role
   - Assign Key Vault Secrets User role
   - Assign Redis Contributor role
   - Configure registry authentication

6. **Update to Application Image** (skipped with flags)
   - Wait for RBAC propagation
   - Update to actual application image
   - Configure environment variables
   - Verify update succeeded

7. **Health Check**
   - Wait for application startup
   - Test health endpoints
   - Report application status

## Idempotent Behavior

The script is designed to be **idempotent** - it can be run multiple times safely:

- ✅ Detects existing resources and reuses them
- ✅ Updates existing deployments rather than failing
- ✅ Skips unnecessary operations
- ✅ Handles partial deployments gracefully

Example - Running twice:

```powershell
# First run - creates everything
.\deploy.ps1

# Second run - updates configuration, doesn't recreate
.\deploy.ps1
```

## Verification and Validation

The script includes automatic verification at each step:

- **Resource Existence**: Confirms each Azure resource was created
- **Deployment Outputs**: Validates ARM template outputs
- **Image Registry**: Confirms image exists in ACR
- **RBAC Propagation**: Waits for and verifies permissions
- **Health Checks**: Tests application endpoints
- **Container Status**: Verifies app is running

## Error Handling

### Automatic Retries

Operations that may have transient failures are automatically retried:

- Infrastructure deployment
- ACR login
- Container image build
- Application deployment
- RBAC assignment
- Container app update

### Manual Recovery

If deployment fails after all retries, the script provides:

- Clear error messages
- Current deployment state
- Manual recovery commands
- Suggested next steps

Example error output:

```text
[✗] RBAC permissions not yet propagated
    This is normal - Azure RBAC can take 5-10 minutes to propagate
    You can retry manually with:
      az containerapp update --name stax-mcp-dev-app --resource-group rg-stax-mcp-dev --image acrstaxmcpdev.azurecr.io/stax-mcp:latest
    Or wait 5-10 minutes and run: .\deploy.ps1 -SkipImageBuild
```

## Exit Codes

| Code | Meaning |
|------|---------|
| `0` | Success - all operations completed |
| `1` | Failure - check output for details |

## Troubleshooting

### Problem: RBAC permissions not propagating

**Solution**: Azure RBAC can take 5-10 minutes to propagate. Wait and retry:

```powershell
.\deploy.ps1 -SkipImageBuild
```

### Problem: Container image build fails

**Solution**: Check Docker and ACR permissions, retry with more attempts:

```powershell
.\deploy.ps1 -MaxRetries 5
```

### Problem: Health check fails

**Solution**: Application may need more time to start. Check Container App logs:

```powershell
az containerapp logs show --name stax-mcp-dev-app --resource-group rg-stax-mcp-dev --follow
```

### Problem: Need to start over

**Solution**: Delete resource group and redeploy:

```powershell
az group delete --name rg-stax-mcp-dev --yes
.\deploy.ps1
```

## Best Practices

1. **First deployment**: Use default parameters to ensure everything works
2. **Updates**: Use `-SkipImageBuild` if you only changed configuration
3. **Production**: Always specify explicit image tags (not `latest`)
4. **Testing**: Use `-InfrastructureOnly` to test infrastructure changes
5. **CI/CD**: Set explicit parameters and capture exit codes

## Advanced Usage

### Environment Variables

You can pre-configure Azure login:

```powershell
az login
az account set --subscription "Production Subscription"
.\deploy.ps1 -Environment prod
```

### Custom Resource Names

```powershell
.\deploy.ps1 -ResourceGroupName "my-custom-rg"
```

### Specific Image Tags

```powershell
.\deploy.ps1 -ContainerImageTag "feature-branch-123"
```

### Combination Flags

```powershell
# Update app configuration without rebuilding image
.\deploy.ps1 -SkipImageBuild -AppOnly
```

## Script Output

The script provides rich output including:

- 📊 Status for each deployment phase
- ✓ Success indicators for completed steps
- ⚠ Warnings for non-critical issues
- ✗ Error indicators for failures
- 📝 Resource information (URLs, names, IDs)
- 💡 Suggested next steps and recovery commands

## Getting Help

View available parameters:

```powershell
Get-Help .\deploy.ps1 -Detailed
```

View examples:

```powershell
Get-Help .\deploy.ps1 -Examples
```
