# Azure Managed Redis Manual Setup

## Overview

Azure Managed Redis with Balanced tier SKUs is not yet supported in ARM templates. Until ARM template support is added, the Redis instance must be created manually via the Azure Portal.

## Required Configuration

Create an Azure Managed Redis instance with the following specifications:

### Basic Settings

- **Name**: `stax-mcp-dev-redis` (for dev environment)
- **Region**: `West US 3` (westus3)
- **Tier**: `Balanced`
- **SKU**: `B0` (0.5 GB)
- **Resource Group**: `rg-stax-mcp-dev`

### Network Settings

- **Public Network Access**: Enabled
- **Minimum TLS Version**: 1.2

### Database Configuration

- **Clustering Policy**: OSS Cluster
- **Eviction Policy**: AllKeys LRU
- **Client Protocol**: Encrypted
- **Port**: 10000

### Modules

Enable the following Redis modules:

- **RedisJSON**: For JSON document storage

### High Availability

- **High Availability**: Enabled (for production environments)
- **Note**: B0 and B1 SKUs do not support active geo-replication

## Creation Steps

1. **Navigate to Azure Portal**
   - Go to <https://portal.azure.com>
   - Sign in with your Azure account

2. **Create Resource**
   - Click "Create a resource"
   - Search for "Azure Managed Redis"
   - Click "Create"

3. **Configure Basic Settings**
   - Subscription: Select your subscription
   - Resource Group: `rg-stax-mcp-dev`
   - Name: `stax-mcp-dev-redis`
   - Region: `West US 3`
   - Tier: Select "Balanced"
   - SKU: Select "B0 (0.5 GB)"

4. **Configure Advanced Settings**
   - Minimum TLS Version: 1.2
   - Public Network Access: Enabled
   - Clustering Policy: OSS Cluster
   - Eviction Policy: AllKeys LRU
   - Enable Module: RedisJSON

5. **Review + Create**
   - Review all settings
   - Click "Create"
   - Wait for deployment to complete (typically 5-10 minutes)

## Post-Creation Configuration

After the Redis instance is created:

### 1. Get Connection String

```powershell
# Get the Redis hostname
$redisName = "stax-mcp-dev-redis"
$resourceGroup = "rg-stax-mcp-dev"

az redis show --name $redisName --resource-group $resourceGroup --query "[hostName,port]" -o tsv
```

The connection string format:

```text
<hostname>:10000,ssl=True,abortConnect=False,password=<access-key>
```

### 2. Store Connection String in Key Vault

```powershell
# Get the access key
$accessKey = az redis list-keys --name $redisName --resource-group $resourceGroup --query "primaryKey" -o tsv

# Store in Key Vault
$keyVaultName = "kv-staxmcpdev"
$connectionString = "${redisName}.westus3.redisenterprise.cache.azure.net:10000,ssl=True,abortConnect=False,password=${accessKey}"

az keyvault secret set --vault-name $keyVaultName --name "Redis--ConnectionString" --value $connectionString
```

### 3. Configure Container App Environment Variable

Update the Container App to reference the Key Vault secret:

```powershell
$containerAppName = "stax-mcp-dev-app"

az containerapp update \
  --name $containerAppName \
  --resource-group $resourceGroup \
  --set-env-vars "Redis__ConnectionString=secretref:redis-connection-string"
```

### 4. Assign RBAC Permissions

Grant the Container App's managed identity access to Redis:

```powershell
# Get the Container App's principal ID
$principalId = az containerapp show --name $containerAppName --resource-group $resourceGroup --query "identity.principalId" -o tsv

# Get the Redis resource ID
$redisId = az redis show --name $redisName --resource-group $resourceGroup --query "id" -o tsv

# Assign Redis Enterprise Contributor role
az role assignment create \
  --assignee $principalId \
  --role "ae349356-3a1b-4a5e-921d-050484c6347e" \
  --scope $redisId
```

## Validation

Test the Redis connection:

```powershell
# Test Redis connectivity
$hostname = "${redisName}.westus3.redisenterprise.cache.azure.net"
$port = 10000

# Using redis-cli (if installed)
redis-cli -h $hostname -p $port --tls --askpass

# Or test from the Container App logs
az containerapp logs show --name $containerAppName --resource-group $resourceGroup --follow
```

## Cost Estimation

- **Balanced B0 SKU**: ~$8-12 per month
- **Capacity**: 0.5 GB memory
- **High Availability**: Included
- **99.9% SLA**: Included

## Future ARM Template Support

**IMPORTANT**: Once Azure adds ARM template support for Balanced tier SKUs, migrate this manual configuration to Infrastructure-as-Code:

1. Update `infrastructure/azure/template.json` with Redis resource
2. Use `Microsoft.Cache/redisEnterprise` resource type
3. Set SKU to `Balanced_B0`
4. Configure all properties to match manual setup
5. Test deployment in non-production environment
6. Document migration process

Track ARM template support:

- Monitor Azure updates and release notes
- Check ARM template schema documentation
- Test in development environment first

## Troubleshooting

### Connection Issues

- Verify public network access is enabled
- Check firewall rules allow your IP
- Validate TLS 1.2 is being used
- Confirm access keys are correct

### Performance Issues

- Monitor memory usage (should stay below 80%)
- Check eviction policy is appropriate
- Verify connection pooling is configured
- Review slow query logs

### High Availability and Geo-Replication

- Note: B0/B1 SKUs do not support geo-replication
- Upgrade to B10+ for geo-replication features
- Plan for regional redundancy separately

## References

- [Azure Managed Redis Overview](https://learn.microsoft.com/en-us/azure/redis/overview)
- [Azure Managed Redis Pricing](https://azure.microsoft.com/pricing/details/managed-redis/)
- [Redis Enterprise Architecture](https://redis.io/docs/latest/operate/rs/)
- [ARM Template Documentation](https://learn.microsoft.com/en-us/azure/templates/)
