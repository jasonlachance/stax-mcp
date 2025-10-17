# Local Configuration Setup

This file explains how to configure your local Azure deployment parameters.

## Quick Start

1. **Copy the template:**

   ```powershell
   Copy-Item infrastructure\azure\parameters.local.json.template infrastructure\azure\parameters.local.json
   ```

2. **Edit the file and add your values:**
   - **subscriptionId**: Your Azure subscription ID (get with `az account show --query id -o tsv`)
   - **staxApiKey**: Your Stax Payments API key
   - **appName**: Application name (default: `stax-mcp`)
   - **environment**: Environment name (`dev`, `staging`, `prod`)
   - **containerImageTag**: Docker image tag (default: `latest`)

3. **Deploy to Azure:**

   ```powershell
   cd infrastructure\azure
   .\deploy.ps1 -Environment dev -Location "West US 3"
   ```

## File Structure

- **parameters.json** - Default parameters (committed to git)
- **parameters.local.json** - Your local overrides (gitignored, never committed)
- **parameters.local.json.template** - Template file (committed to git)

## Security Notes

- `parameters.local.json` is excluded by `.gitignore`
- Never commit sensitive values to git
- Use Azure Key Vault for production secrets
- The template file contains only placeholders

## Getting Your Azure Subscription ID

```powershell
# Login to Azure
az login

# List subscriptions
az account list --output table

# Get current subscription ID
az account show --query id -o tsv

# Set a specific subscription (if you have multiple)
az account set --subscription "YOUR_SUBSCRIPTION_ID"
```

## Alternative: Environment Variables

If you prefer environment variables, the deployment script also accepts:

```powershell
$env:AZURE_SUBSCRIPTION_ID = "your-subscription-id"
$env:STAX_API_KEY = "your-api-key"
.\deploy.ps1 -Environment dev
```

## Next Steps

After configuring your local parameters:

1. **Authenticate to Azure:** `az login`
2. **Set subscription context:** `az account set --subscription YOUR_ID`
3. **Run deployment:** `.\deploy.ps1 -Environment dev -Location "West US 3"`
4. **Verify infrastructure:** Check Azure Portal for created resources

---

**Important:** Never commit `parameters.local.json` to git. It contains sensitive information.
