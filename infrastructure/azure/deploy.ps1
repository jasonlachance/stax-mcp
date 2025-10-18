# Azure Deployment Script for Stax MCP Server
# Three-phase deployment: Infrastructure -> Application -> Role Assignments
param(
    [Parameter(Mandatory=$false)]
    [string]$Environment = "dev",

    [Parameter(Mandatory=$false)]
    [ValidateSet("West US 3", "East US", "West Europe", "Southeast Asia")]
    [string]$Location = "West US 3",

    [Parameter(Mandatory=$false)]
    [string]$ContainerImageTag = "latest",

    [Parameter(Mandatory=$false)]
    [string]$ResourceGroupName,

    [Parameter(Mandatory=$false)]
    [switch]$InfrastructureOnly,

    [Parameter(Mandatory=$false)]
    [switch]$SkipImageBuild,

    [Parameter(Mandatory=$false)]
    [switch]$AppOnly,

    [Parameter(Mandatory=$false)]
    [switch]$RbacOnly
)

# Set error action preference for consistent error handling
$ErrorActionPreference = "Stop"

# Set default resource group name if not provided
if (-not $ResourceGroupName) {
    $ResourceGroupName = "rg-stax-mcp-$Environment"
}

# =============================================================================
# HELPER FUNCTIONS
# =============================================================================

function Get-InfrastructureOutputs {
    param(
        [Parameter(Mandatory=$true)]
        [string]$ResourceGroupName
    )

    Write-Host "Retrieving existing infrastructure information..." -ForegroundColor Cyan

    $latestInfraDeployment = az deployment group list `
        --resource-group $ResourceGroupName `
        --query "[?contains(name, 'stax-mcp-infra')] | sort_by(@, &properties.timestamp) | [-1]" `
        --output json | ConvertFrom-Json

    if (-not $latestInfraDeployment) {
        Write-Error "No infrastructure deployment found. Run without -AppOnly or -RbacOnly first."
        exit 1
    }

    $infraOutputs = az deployment group show `
        --resource-group $ResourceGroupName `
        --name $latestInfraDeployment.name `
        --query "properties.outputs" `
        --output json | ConvertFrom-Json

    return @{
        RegistryName = $infraOutputs.containerRegistryName.value
        RegistryServer = $infraOutputs.containerRegistryLoginServer.value
        ContainerAppEnvId = $infraOutputs.containerAppEnvId.value
        AppInsightsConnectionString = $infraOutputs.applicationInsightsConnectionString.value
        KeyVaultUrl = $infraOutputs.keyVaultUrl.value
        KeyVaultName = $infraOutputs.keyVaultName.value
        RedisCacheName = $infraOutputs.redisCacheName.value
        RedisCacheHostName = $infraOutputs.redisCacheHostName.value
        RedisCacheSslPort = $infraOutputs.redisCacheSslPort.value
    }
}

function Show-DeploymentStatus {
    param(
        [Parameter(Mandatory=$true)]
        [hashtable]$State,

        [Parameter(Mandatory=$false)]
        [string]$FailurePhase,

        [Parameter(Mandatory=$false)]
        [string]$FailureMessage
    )

    Write-Host ""

    if ($FailurePhase) {
        # Immediate failure - show error banner
        Write-Host "==========================================================" -ForegroundColor Red
        Write-Host " DEPLOYMENT FAILED: $FailurePhase" -ForegroundColor Red
        Write-Host "==========================================================" -ForegroundColor Red
        if ($FailureMessage) {
            Write-Host $FailureMessage -ForegroundColor Yellow
        }
        Write-Error "Deployment failed. See error details above."
    }
    elseif ($State.OverallSuccess) {
        # Complete success
        Write-Host "==========================================================" -ForegroundColor Green
        Write-Host " DEPLOYMENT COMPLETED SUCCESSFULLY!" -ForegroundColor Green
        Write-Host "==========================================================" -ForegroundColor Green
    }
    else {
        # Partial success with warnings
        Write-Host "==========================================================" -ForegroundColor Yellow
        Write-Host " DEPLOYMENT COMPLETED WITH WARNINGS" -ForegroundColor Yellow
        Write-Host "==========================================================" -ForegroundColor Yellow
        Write-Host ""
        Write-Host "Deployment Status:" -ForegroundColor Cyan
        if ($State.InfrastructureDeployed) { Write-Host "  Infrastructure: ✓ OK" -ForegroundColor Green } else { Write-Host "  Infrastructure: SKIPPED" -ForegroundColor Gray }
        if ($State.ImageBuilt) { Write-Host "  Image Build: ✓ OK" -ForegroundColor Green } elseif (-not $SkipImageBuild -and -not $RbacOnly) { Write-Host "  Image Build: ✗ FAILED" -ForegroundColor Red } else { Write-Host "  Image Build: SKIPPED" -ForegroundColor Gray }
        if ($State.AppDeployed) { Write-Host "  App Deployment: ✓ OK" -ForegroundColor Green } else { Write-Host "  App Deployment: SKIPPED" -ForegroundColor Gray }
        if ($State.RbacConfigured) { Write-Host "  RBAC: ✓ OK" -ForegroundColor Green } else { Write-Host "  RBAC: ✗ FAILED" -ForegroundColor Red }
        if ($State.RegistryConfigured) { Write-Host "  Registry Config: ✓ OK" -ForegroundColor Green } elseif ($State.RbacConfigured) { Write-Host "  Registry Config: ✗ FAILED" -ForegroundColor Red } else { Write-Host "  Registry Config: SKIPPED" -ForegroundColor Gray }
        if ($State.AppUpdated) { Write-Host "  App Update: ✓ OK" -ForegroundColor Green } elseif (-not $SkipImageBuild -and -not $AppOnly -and -not $RbacOnly) { Write-Host "  App Update: ✗ FAILED" -ForegroundColor Red } else { Write-Host "  App Update: SKIPPED" -ForegroundColor Gray }
    }
}

# =============================================================================
# MAIN SCRIPT
# =============================================================================

Write-Host " Deploying Stax MCP Server to Azure" -ForegroundColor Green
Write-Host "Environment: $Environment" -ForegroundColor Yellow
Write-Host "Location: $Location" -ForegroundColor Yellow
Write-Host "Resource Group: $ResourceGroupName" -ForegroundColor Yellow
Write-Host "Container Image Tag: $ContainerImageTag" -ForegroundColor Yellow

# Initialize deployment state tracking
$deploymentState = @{
    InfrastructureDeployed = $false
    ImageBuilt = $false
    AppDeployed = $false
    RbacConfigured = $false
    RegistryConfigured = $false
    AppUpdated = $false
    OverallSuccess = $true
}

# Check if Azure CLI is installed
if (-not (Get-Command az -ErrorAction SilentlyContinue)) {
    Write-Error "Azure CLI is not installed. Please install it first: https://aka.ms/installazurecliwindows"
    exit 1
}

# Login check
$account = az account show --query "name" --output tsv --only-show-errors 2>$null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Please login to Azure..." -ForegroundColor Yellow
    az login
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Failed to login to Azure"
        exit 1
    }
    $account = az account show --query "name" --output tsv --only-show-errors
}

Write-Host "[OK] Logged in to Azure account: $account" -ForegroundColor Green

# Create resource group if it doesn't exist
Write-Host "Creating resource group $ResourceGroupName..." -ForegroundColor Cyan
az group create --name $ResourceGroupName --location $Location --output table
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to create resource group"
    exit 1
}

# =============================================================================
# PHASE 1: INFRASTRUCTURE DEPLOYMENT
# Deploy: ACR, Key Vault, Log Analytics, App Insights, Container App Environment
# =============================================================================
if (-not $AppOnly -and -not $RbacOnly) {
    Write-Host ""
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host " PHASE 1: INFRASTRUCTURE DEPLOYMENT" -ForegroundColor Yellow
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host "Deploying: ACR, Key Vault, Log Analytics, App Insights, Environment" -ForegroundColor Gray

    $infraDeploymentName = "stax-mcp-infra-$(Get-Date -Format 'yyyyMMdd-HHmmss')"

    az deployment group create `
        --resource-group $ResourceGroupName `
        --template-file "infrastructure.json" `
        --parameters appName=stax-mcp `
        --parameters environment=$Environment `
        --parameters location="$Location" `
        --name $infraDeploymentName `
        --mode Incremental `
        --output table

    if ($LASTEXITCODE -ne 0) {
        $deploymentState.InfrastructureDeployed = $false
        $deploymentState.OverallSuccess = $false
        Show-DeploymentStatus -State $deploymentState -FailurePhase "Infrastructure Phase"
        exit 1
    }

    # Get infrastructure outputs
    $infraOutputs = az deployment group show `
        --resource-group $ResourceGroupName `
        --name $infraDeploymentName `
        --query "properties.outputs" `
        --output json | ConvertFrom-Json

    $registryName = $infraOutputs.containerRegistryName.value
    $registryServer = $infraOutputs.containerRegistryLoginServer.value
    $containerAppEnvId = $infraOutputs.containerAppEnvId.value
    $appInsightsConnectionString = $infraOutputs.applicationInsightsConnectionString.value
    $keyVaultUrl = $infraOutputs.keyVaultUrl.value
    $keyVaultName = $infraOutputs.keyVaultName.value
    $redisCacheName = $infraOutputs.redisCacheName.value
    $redisCacheHostName = $infraOutputs.redisCacheHostName.value
    $redisCacheSslPort = $infraOutputs.redisCacheSslPort.value

    Write-Host "[OK] Infrastructure deployed successfully!" -ForegroundColor Green
    Write-Host "   Registry: $registryServer" -ForegroundColor Gray
    Write-Host "   Key Vault: $keyVaultUrl" -ForegroundColor Gray
    Write-Host "   Redis Cache: $redisCacheHostName" -ForegroundColor Gray
    $deploymentState.InfrastructureDeployed = $true

    if ($InfrastructureOnly) {
        Write-Host ""
        Write-Host "[OK] Infrastructure-only deployment completed!" -ForegroundColor Green
        Write-Host "Next: Build and push container image, then run with -AppOnly" -ForegroundColor Yellow
        exit 0
    }
} else {
    # Get existing infrastructure outputs for App-only or RBAC-only deployments
    $infraInfo = Get-InfrastructureOutputs -ResourceGroupName $ResourceGroupName
    $registryName = $infraInfo.RegistryName
    $registryServer = $infraInfo.RegistryServer
    $containerAppEnvId = $infraInfo.ContainerAppEnvId
    $appInsightsConnectionString = $infraInfo.AppInsightsConnectionString
    $keyVaultUrl = $infraInfo.KeyVaultUrl
    $keyVaultName = $infraInfo.KeyVaultName
    $redisCacheName = $infraInfo.RedisCacheName
    $redisCacheHostName = $infraInfo.RedisCacheHostName
    $redisCacheSslPort = $infraInfo.RedisCacheSslPort
}

# =============================================================================
# BUILD & PUSH PHASE (if not skipped and not RBAC-only)
# Build the actual application image and push to ACR
# =============================================================================
if (-not $SkipImageBuild -and -not $RbacOnly) {
    Write-Host ""
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host " BUILD & PUSH PHASE" -ForegroundColor Yellow
    Write-Host "==========================================================" -ForegroundColor Cyan

    # Login to ACR
    Write-Host "   Logging in to Container Registry..." -ForegroundColor Cyan
    az acr login --name $registryName --only-show-errors
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Failed to login to Container Registry"
        exit 1
    }

    # Build image on Azure (cloud-native build with correct platform)
    $imageName = "stax-mcp"
    Write-Host "   Building Docker image on Azure ACR: ${imageName}:${ContainerImageTag}" -ForegroundColor Cyan
    Write-Host "   Platform: linux/amd64 (native Azure build)" -ForegroundColor Gray

    Push-Location ..\..\
    az acr build `
        --registry $registryName `
        --image "${imageName}:$ContainerImageTag" `
        --platform linux/amd64 `
        --file Dockerfile `
        .

    if ($LASTEXITCODE -ne 0) {
        Pop-Location
        $deploymentState.ImageBuilt = $false
        $deploymentState.OverallSuccess = $false
        Show-DeploymentStatus -State $deploymentState -FailurePhase "Image Build Phase"
        exit 1
    }
    Pop-Location

    Write-Host "[OK] Container image built and pushed successfully!" -ForegroundColor Green
    $deploymentState.ImageBuilt = $true
}

# =============================================================================
# PHASE 2: APPLICATION DEPLOYMENT
# Deploy Container App with init container (public image, no permissions needed)
# =============================================================================
if (-not $RbacOnly) {
    Write-Host ""
    Write-Host "=========================================================" -ForegroundColor Cyan
    Write-Host " PHASE 2: APPLICATION DEPLOYMENT" -ForegroundColor Yellow
    Write-Host "=========================================================" -ForegroundColor Cyan

    # Init Container Strategy:
    # Deploy with public image first to avoid chicken-and-egg problem.
    # Container App needs managed identity -> Identity needs to exist for RBAC ->
    # RBAC grants ACR Pull -> Then we can use ACR images.
    # After RBAC is configured, the Update Phase switches to the actual ACR image.
    $containerImage = "mcr.microsoft.com/azuredocs/containerapps-helloworld:latest"

    Write-Host "Deploying Container App with init container (permissions not yet granted)" -ForegroundColor Gray
    Write-Host "Image: $containerImage" -ForegroundColor Gray

    $appDeploymentName = "stax-mcp-app-$(Get-Date -Format 'yyyyMMdd-HHmmss')"

    az deployment group create `
        --resource-group $ResourceGroupName `
        --template-file "app.json" `
        --parameters appName=stax-mcp `
        --parameters environment=$Environment `
        --parameters location="$Location" `
        --parameters containerImage=$containerImage `
        --parameters containerAppEnvId=$containerAppEnvId `
        --parameters containerRegistryServer=$registryServer `
        --parameters applicationInsightsConnectionString=$appInsightsConnectionString `
        --parameters keyVaultUrl=$keyVaultUrl `
        --name $appDeploymentName `
        --mode Incremental `
        --output table

    if ($LASTEXITCODE -ne 0) {
        $deploymentState.AppDeployed = $false
        $deploymentState.OverallSuccess = $false
        Show-DeploymentStatus -State $deploymentState -FailurePhase "Application Phase"
        exit 1
    }

    # Get application outputs
    $appOutputs = az deployment group show `
        --resource-group $ResourceGroupName `
        --name $appDeploymentName `
        --query "properties.outputs" `
        --output json | ConvertFrom-Json

    $containerAppName = $appOutputs.containerAppName.value
    $containerAppFqdn = $appOutputs.containerAppFqdn.value
    $containerAppPrincipalId = $appOutputs.containerAppPrincipalId.value

    Write-Host "[OK] Container App deployed successfully!" -ForegroundColor Green
    Write-Host "   App Name: $containerAppName" -ForegroundColor Gray
    Write-Host "   FQDN: $containerAppFqdn" -ForegroundColor Gray
    Write-Host "   Managed Identity: $containerAppPrincipalId" -ForegroundColor Gray
    $deploymentState.AppDeployed = $true
} else {
    # Get existing app outputs for RBAC-only deployment
    Write-Host "Retrieving existing Container App information..." -ForegroundColor Cyan

    $latestAppDeployment = az deployment group list `
        --resource-group $ResourceGroupName `
        --query "[?contains(name, 'stax-mcp-app')] | sort_by(@, &properties.timestamp) | [-1]" `
        --output json | ConvertFrom-Json

    if (-not $latestAppDeployment) {
        Write-Error "No application deployment found. Run without -RbacOnly first."
        exit 1
    }

    $appOutputs = az deployment group show `
        --resource-group $ResourceGroupName `
        --name $latestAppDeployment.name `
        --query "properties.outputs" `
        --output json | ConvertFrom-Json

    $containerAppName = $appOutputs.containerAppName.value
    $containerAppFqdn = $appOutputs.containerAppFqdn.value
    $containerAppPrincipalId = $appOutputs.containerAppPrincipalId.value
}

# =============================================================================
# PHASE 3: ROLE ASSIGNMENTS
# Grant Container App's managed identity access to ACR and Key Vault
# =============================================================================
Write-Host ""
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " PHASE 3: ROLE ASSIGNMENTS" -ForegroundColor Yellow
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "Granting permissions to managed identity: $containerAppPrincipalId" -ForegroundColor Gray

# Wait a moment for the managed identity to propagate
Write-Host "   Waiting 15 seconds for managed identity propagation..." -ForegroundColor Gray
Start-Sleep -Seconds 15

$rbacDeploymentName = "stax-mcp-rbac-$(Get-Date -Format 'yyyyMMdd-HHmmss')"

az deployment group create `
    --resource-group $ResourceGroupName `
    --template-file "rbac.json" `
    --parameters appName=stax-mcp `
    --parameters environment=$Environment `
    --parameters containerAppPrincipalId=$containerAppPrincipalId `
    --parameters keyVaultName=$keyVaultName `
    --parameters containerRegistryName=$registryName `
    --parameters redisCacheName=$redisCacheName `
    --name $rbacDeploymentName `
    --mode Incremental `
    --output table

if ($LASTEXITCODE -ne 0) {
    $deploymentState.RbacConfigured = $false
    $deploymentState.OverallSuccess = $false
    Show-DeploymentStatus -State $deploymentState -FailurePhase "RBAC Phase" -FailureMessage "Infrastructure and app are deployed but permissions are missing."
    exit 1
} else {
    Write-Host "[OK] Role assignments created successfully!" -ForegroundColor Green
    $deploymentState.RbacConfigured = $true

    # Configure Container App to use system identity for ACR authentication
    Write-Host "   Configuring Container App registry authentication..." -ForegroundColor Gray
    az containerapp registry set `
        --name $containerAppName `
        --resource-group $ResourceGroupName `
        --server $registryServer `
        --identity system

    if ($LASTEXITCODE -eq 0) {
        Write-Host "   [OK] Registry configured to use system-assigned identity" -ForegroundColor Green
        $deploymentState.RegistryConfigured = $true
    } else {
        $deploymentState.RegistryConfigured = $false
        $deploymentState.OverallSuccess = $false
        Show-DeploymentStatus -State $deploymentState -FailurePhase "Registry Configuration"
        exit 1
    }
}

# =============================================================================
# UPDATE PHASE: Switch to actual application image (if we used init container)
# =============================================================================
if (-not $AppOnly -and -not $RbacOnly) {
    Write-Host ""
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host " UPDATE PHASE: SWITCHING TO APPLICATION IMAGE" -ForegroundColor Yellow
    Write-Host "==========================================================" -ForegroundColor Cyan

    $actualImage = "$registryServer/stax-mcp:$ContainerImageTag"
    Write-Host "Updating Container App to use: $actualImage" -ForegroundColor Gray

    # Retry logic for RBAC propagation delays
    $maxRetries = 5
    $retryCount = 0
    $retryDelay = 30
    $updateSucceeded = $false

    while ($retryCount -lt $maxRetries -and -not $updateSucceeded) {
        if ($retryCount -eq 0) {
            Write-Host "   Initial wait: 60 seconds for role assignments to propagate..." -ForegroundColor Gray
            Start-Sleep -Seconds 60
        } else {
            Write-Host "   Retry $retryCount of $maxRetries - waiting $retryDelay seconds..." -ForegroundColor Yellow
            Start-Sleep -Seconds $retryDelay
        }

        Write-Host "   Attempting to update Container App to ACR image..." -ForegroundColor Cyan

        # Build Redis connection string (SSL enabled, using managed identity)
        $redisConnectionString = "${redisCacheHostName}:${redisCacheSslPort},ssl=True,abortConnect=False"

        # Step 1: Update ingress to ensure port is set correctly
        Write-Host "   Setting ingress target port to 8080..." -ForegroundColor Gray
        az containerapp ingress update `
            --name $containerAppName `
            --resource-group $ResourceGroupName `
            --target-port 8080 `
            --output none > $null

        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Failed to update ingress port, but continuing..."
        } else {
            Write-Host "   [OK] Ingress port set to 8080" -ForegroundColor Gray
        }

        # Step 2: Update container image and environment variables
        # Capture the full error output
        $updateOutput = az containerapp update `
            --name $containerAppName `
            --resource-group $ResourceGroupName `
            --image $actualImage `
            --set-env-vars `
                ASPNETCORE_ENVIRONMENT=$Environment `
                "ApplicationInsights__ConnectionString=$appInsightsConnectionString" `
                "KeyVault__Url=$keyVaultUrl" `
                "Redis__ConnectionString=$redisConnectionString" `
            --output table 2>&1

        if ($LASTEXITCODE -eq 0) {
            $updateSucceeded = $true
            $deploymentState.AppUpdated = $true
            Write-Host "[OK] Container App updated to use application image!" -ForegroundColor Green
            Write-Output $updateOutput
        } else {
            $retryCount++
            $errorMessage = $updateOutput | Out-String

            if ($errorMessage -match "UNAUTHORIZED|authentication required") {
                if ($retryCount -lt $maxRetries) {
                    Write-Warning "Authentication failed - RBAC permissions not yet propagated"
                    Write-Host "   This is normal - Azure RBAC can take 5-10 minutes to propagate" -ForegroundColor Gray
                    $retryDelay = $retryDelay + 30  # Increase delay with each retry
                } else {
                    Write-Warning "Container App update failed after $maxRetries attempts"
                    Write-Host "RBAC permissions may need more time. You can retry manually with:" -ForegroundColor Yellow
                    Write-Host "az containerapp update --name $containerAppName --resource-group $ResourceGroupName --image $actualImage" -ForegroundColor Yellow
                    Write-Host "`nOr wait 5-10 minutes and run: .\deploy.ps1 -SkipImageBuild" -ForegroundColor Yellow
                    $deploymentState.AppUpdated = $false
                    $deploymentState.OverallSuccess = $false
                }
            } else {
                $deploymentState.AppUpdated = $false
                $deploymentState.OverallSuccess = $false
                Write-Output $errorMessage
                Show-DeploymentStatus -State $deploymentState -FailurePhase "Container App Update" -FailureMessage "Update failed with unexpected error. See details above."
                exit 1
            }
        }
    }
}


# =============================================================================
# DEPLOYMENT SUMMARY
# =============================================================================
Show-DeploymentStatus -State $deploymentState

Write-Host ""
Write-Host "Application URL:      https://$containerAppFqdn" -ForegroundColor Yellow
Write-Host "Container Registry:   $registryServer" -ForegroundColor Yellow
Write-Host "Application Insights: $appInsightsConnectionString" -ForegroundColor Yellow
Write-Host "Key Vault URL:        $keyVaultUrl" -ForegroundColor Yellow
Write-Host ""

# Validate deployment health (only if we deployed the actual app)
if (-not $AppOnly -and -not $RbacOnly) {
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host " HEALTH CHECK" -ForegroundColor Yellow
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host "Waiting 45 seconds for application to start..." -ForegroundColor Gray
    Start-Sleep -Seconds 45

    $healthUrl = "https://$containerAppFqdn/health/ready"
    try {
        $response = Invoke-WebRequest -Uri $healthUrl -Method Get -TimeoutSec 10 -UseBasicParsing -ErrorAction Stop
        if ($response.StatusCode -eq 200) {
            Write-Host "[OK] Health check passed! Application is running." -ForegroundColor Green
        }
    } catch {
        Write-Warning "Health check failed or application still starting: $_"
        Write-Host "Manual verification recommended: $healthUrl" -ForegroundColor Yellow
    }
}

Write-Host ""
Write-Host "Deployment Information:" -ForegroundColor Cyan
Write-Host "  Infrastructure:    infrastructure.json" -ForegroundColor White
Write-Host "  Application:       app.json" -ForegroundColor White
Write-Host "  Role Assignments:  rbac.json" -ForegroundColor White
Write-Host ""
Write-Host "Re-run Options:" -ForegroundColor Cyan
Write-Host "  Infrastructure only:    .\deploy.ps1 -InfrastructureOnly" -ForegroundColor White
Write-Host "  Application only:       .\deploy.ps1 -AppOnly" -ForegroundColor White
Write-Host "  RBAC only:              .\deploy.ps1 -RbacOnly" -ForegroundColor White
Write-Host "  Skip image build:       .\deploy.ps1 -SkipImageBuild" -ForegroundColor White

# Exit with appropriate code
if (-not $deploymentState.OverallSuccess) {
    Write-Host ""
    Write-Host "Deployment completed with failures. See warnings above." -ForegroundColor Yellow
    exit 1
}
