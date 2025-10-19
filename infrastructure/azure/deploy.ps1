# Azure Deployment Script for Stax MCP Server
# Idempotent, resilient deployment with verification at each step
# Deployment order: Infrastructure -> Build & Push -> Application -> RBAC -> Update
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
    [switch]$RbacOnly,

    [Parameter(Mandatory=$false)]
    [int]$MaxRetries = 3,

    [Parameter(Mandatory=$false)]
    [int]$RetryDelaySeconds = 30
)

# Set error action preference for consistent error handling
$ErrorActionPreference = "Stop"

# Validate parameter combinations
if ($InfrastructureOnly -and $AppOnly) {
    Write-Error "Cannot specify both -InfrastructureOnly and -AppOnly"
    exit 1
}

if ($InfrastructureOnly -and $RbacOnly) {
    Write-Error "Cannot specify both -InfrastructureOnly and -RbacOnly"
    exit 1
}

if ($AppOnly -and $RbacOnly) {
    Write-Error "Cannot specify both -AppOnly and -RbacOnly"
    exit 1
}

# Set default resource group name if not provided
if (-not $ResourceGroupName) {
    $ResourceGroupName = "rg-stax-mcp-$Environment"
}

# =============================================================================
# HELPER FUNCTIONS
# =============================================================================

function Write-Status {
    param(
        [Parameter(Mandatory=$true)]
        [string]$Message,

        [Parameter(Mandatory=$false)]
        [ValidateSet("Info", "Success", "Warning", "Error", "Section")]
        [string]$Type = "Info"
    )

    switch ($Type) {
        "Section" { Write-Host "`n$('=' * 70)" -ForegroundColor Cyan; Write-Host " $Message" -ForegroundColor Yellow; Write-Host "$('=' * 70)" -ForegroundColor Cyan }
        "Success" { Write-Host "[✓] $Message" -ForegroundColor Green }
        "Warning" { Write-Host "[!] $Message" -ForegroundColor Yellow }
        "Error"   { Write-Host "[✗] $Message" -ForegroundColor Red }
        default   { Write-Host "    $Message" -ForegroundColor Gray }
    }
}

function Invoke-WithRetry {
    param(
        [Parameter(Mandatory=$true)]
        [scriptblock]$ScriptBlock,

        [Parameter(Mandatory=$true)]
        [string]$OperationName,

        [Parameter(Mandatory=$false)]
        [int]$MaxAttempts = $MaxRetries,

        [Parameter(Mandatory=$false)]
        [int]$DelaySeconds = $RetryDelaySeconds,

        [Parameter(Mandatory=$false)]
        [scriptblock]$VerificationBlock
    )

    $attempt = 0
    while ($attempt -lt $MaxAttempts) {
        $attempt++
        try {
            Write-Status "Attempting $OperationName (attempt $attempt of $MaxAttempts)..." -Type Info
            $result = & $ScriptBlock

            # If verification block provided, run it
            if ($VerificationBlock) {
                $verified = & $VerificationBlock
                if (-not $verified) {
                    throw "Verification failed for $OperationName"
                }
            }

            Write-Status "$OperationName succeeded" -Type Success
            return $result
        }
        catch {
            if ($attempt -lt $MaxAttempts) {
                Write-Status "$OperationName failed: $_" -Type Warning
                Write-Status "Retrying in $DelaySeconds seconds..." -Type Info
                Start-Sleep -Seconds $DelaySeconds
            }
            else {
                Write-Status "$OperationName failed after $MaxAttempts attempts" -Type Error
                throw
            }
        }
    }
}

function Test-AzureResource {
    param(
        [Parameter(Mandatory=$true)]
        [string]$ResourceType,

        [Parameter(Mandatory=$true)]
        [string]$ResourceName,

        [Parameter(Mandatory=$true)]
        [string]$ResourceGroup
    )

    $resource = az resource show `
        --resource-group $ResourceGroup `
        --name $ResourceName `
        --resource-type $ResourceType `
        --query "id" `
        --output tsv 2>$null

    return ($LASTEXITCODE -eq 0 -and $resource)
}

function Get-DeploymentOutputs {
    param(
        [Parameter(Mandatory=$true)]
        [string]$ResourceGroup,

        [Parameter(Mandatory=$true)]
        [string]$DeploymentNamePattern
    )

    # Get the most recent deployment matching the pattern
    $deployments = az deployment group list `
        --resource-group $ResourceGroup `
        --output json | ConvertFrom-Json

    # Filter and sort in PowerShell to avoid JMESPath complexity
    $deployment = $deployments |
        Where-Object { $_.name -like "*$DeploymentNamePattern*" } |
        Sort-Object { $_.properties.timestamp } -Descending |
        Select-Object -First 1

    if (-not $deployment) {
        return $null
    }

    $outputs = az deployment group show `
        --resource-group $ResourceGroup `
        --name $deployment.name `
        --query "properties.outputs" `
        --output json | ConvertFrom-Json

    return $outputs
}

function Wait-ForResourceReady {
    param(
        [Parameter(Mandatory=$true)]
        [scriptblock]$CheckBlock,

        [Parameter(Mandatory=$true)]
        [string]$ResourceName,

        [Parameter(Mandatory=$false)]
        [int]$TimeoutSeconds = 300,

        [Parameter(Mandatory=$false)]
        [int]$CheckIntervalSeconds = 10
    )

    Write-Status "Waiting for $ResourceName to be ready..." -Type Info
    $elapsed = 0

    while ($elapsed -lt $TimeoutSeconds) {
        if (& $CheckBlock) {
            Write-Status "$ResourceName is ready" -Type Success
            return $true
        }

        Start-Sleep -Seconds $CheckIntervalSeconds
        $elapsed += $CheckIntervalSeconds
        Write-Host "." -NoNewline
    }

    Write-Host ""
    Write-Status "$ResourceName did not become ready within $TimeoutSeconds seconds" -Type Warning
    return $false
}

# =============================================================================
# MAIN SCRIPT
# =============================================================================

# Ensure we're in the correct directory (infrastructure/azure)
$scriptPath = Split-Path -Parent $MyInvocation.MyCommand.Path
if ($scriptPath) {
    Set-Location $scriptPath
}

Write-Status "Stax MCP Server - Azure Deployment" -Type Section
Write-Status "Script Location: $(Get-Location)"
Write-Status "Environment: $Environment"
Write-Status "Location: $Location"
Write-Status "Resource Group: $ResourceGroupName"
Write-Status "Container Image Tag: $ContainerImageTag"

# Initialize deployment state tracking
$deploymentState = @{
    InfrastructureDeployed = $false
    ImageBuilt = $false
    AppDeployed = $false
    RbacConfigured = $false
    AppUpdated = $false
    OverallSuccess = $true
}

# =============================================================================
# STEP 1: PREREQUISITES CHECK
# =============================================================================

Write-Status "Prerequisites Check" -Type Section

# Check Azure CLI
if (-not (Get-Command az -ErrorAction SilentlyContinue)) {
    Write-Status "Azure CLI is not installed" -Type Error
    Write-Host "Install from: https://aka.ms/installazurecliwindows" -ForegroundColor Yellow
    exit 1
}
Write-Status "Azure CLI found" -Type Success

# Verify Azure login
$account = az account show --query "name" --output tsv 2>$null
if ($LASTEXITCODE -ne 0) {
    Write-Status "Not logged in to Azure. Initiating login..." -Type Info
    az login --output none
    if ($LASTEXITCODE -ne 0) {
        Write-Status "Azure login failed" -Type Error
        exit 1
    }
    $account = az account show --query "name" --output tsv 2>$null
}
Write-Status "Logged in to Azure account: $account" -Type Success

# Create or verify resource group
Write-Status "Ensuring resource group exists: $ResourceGroupName" -Type Info
az group create --name $ResourceGroupName --location $Location --output none
if ($LASTEXITCODE -ne 0) {
    Write-Status "Failed to create resource group" -Type Error
    exit 1
}
Write-Status "Resource group ready" -Type Success

# =============================================================================
# STEP 2: INFRASTRUCTURE DEPLOYMENT
# =============================================================================

if (-not $AppOnly -and -not $RbacOnly) {
    Write-Status "Infrastructure Deployment" -Type Section
    Write-Status "Deploying: ACR, Key Vault, Log Analytics, App Insights, Container App Environment, Redis Cache"

    # Validate template files exist
    $requiredTemplates = @("infrastructure.json", "app.json", "rbac.json")
    $missingTemplates = $requiredTemplates | Where-Object { -not (Test-Path $_) }
    if ($missingTemplates) {
        Write-Status "Missing required template files: $($missingTemplates -join ', ')" -Type Error
        Write-Status "Ensure you are running the script from the infrastructure/azure directory" -Type Info
        exit 1
    }

    # Check Redis Cache module compatibility before deployment
    # Redis name format: redis-{appName}{environment} (no hyphens between parts)
    $resourcePrefix = "stax-mcp-$Environment"
    $expectedRedisCacheName = "redis-$($resourcePrefix.Replace('-', ''))"
    $expectedModules = @("RedisJSON")

    Write-Status "Checking existing Redis Cache configuration..." -Type Info

    # Temporarily allow command to fail if resource doesn't exist
    $previousErrorActionPreference = $ErrorActionPreference
    $ErrorActionPreference = "Continue"

    $existingRedis = az redisenterprise show --name $expectedRedisCacheName --resource-group $ResourceGroupName 2>$null | ConvertFrom-Json

    $ErrorActionPreference = $previousErrorActionPreference

    if ($existingRedis) {
        Write-Status "Found existing Redis Cache: $expectedRedisCacheName" -Type Info

        # Get the database to check modules (default database is implicitly used)
        $existingDatabase = az redisenterprise database show `
            --cluster-name $expectedRedisCacheName `
            --resource-group $ResourceGroupName 2>$null | ConvertFrom-Json

        if ($existingDatabase) {
            # Handle case where modules might be null or empty
            $currentModules = @()
            if ($existingDatabase.modules) {
                $currentModules = $existingDatabase.modules | ForEach-Object { $_.name }
            }

            $currentModulesDisplay = if ($currentModules.Count -gt 0) { $currentModules -join ', ' } else { "(none)" }
            Write-Status "Current modules: $currentModulesDisplay" -Type Info
            Write-Status "Expected modules: $($expectedModules -join ', ')" -Type Info

            # Compare modules
            $modulesMatch = $true
            foreach ($module in $expectedModules) {
                if ($module -notin $currentModules) {
                    $modulesMatch = $false
                    break
                }
            }

            if (-not $modulesMatch) {
                Write-Status "Module mismatch detected - Redis modules cannot be modified after creation" -Type Warning
                Write-Status "Current modules: $currentModulesDisplay" -Type Warning
                Write-Status "Required modules: $($expectedModules -join ', ')" -Type Warning
                Write-Status "Automatically deleting and recreating Redis Cache with correct modules..." -Type Warning
                Write-Status "Note: Any existing data in Redis will be lost" -Type Warning

                # Delete existing Redis Cache
                Write-Status "Deleting existing Redis Cache..." -Type Info
                az redisenterprise delete `
                    --name $expectedRedisCacheName `
                    --resource-group $ResourceGroupName `
                    --yes `
                    --no-wait

                Write-Status "Waiting for Redis Cache deletion to complete..." -Type Info
                $deleteComplete = $false
                $maxWaitMinutes = 15
                $waitStart = Get-Date

                # Temporarily allow command to fail when checking if resource is deleted
                $previousErrorActionPreference = $ErrorActionPreference
                $ErrorActionPreference = "Continue"

                while (-not $deleteComplete -and ((Get-Date) - $waitStart).TotalMinutes -lt $maxWaitMinutes) {
                    Start-Sleep -Seconds 30
                    $checkRedis = az redisenterprise show --name $expectedRedisCacheName --resource-group $ResourceGroupName 2>$null
                    if (-not $checkRedis) {
                        $deleteComplete = $true
                        Write-Status "Redis Cache deleted successfully" -Type Success
                    } else {
                        Write-Host "." -NoNewline
                    }
                }

                $ErrorActionPreference = $previousErrorActionPreference

                if (-not $deleteComplete) {
                    Write-Status "Redis Cache deletion is taking longer than expected" -Type Warning
                    Write-Status "The deployment will attempt to create a new Redis Cache" -Type Info
                    Write-Status "If it fails, wait a few minutes and re-run the script" -Type Info
                }
            } else {
                Write-Status "Redis Cache modules match expected configuration" -Type Success
            }
        }
    } else {
        Write-Status "No existing Redis Cache found - will create new one" -Type Info
    }

    $infraDeploymentName = "stax-mcp-infra-$(Get-Date -Format 'yyyyMMdd-HHmmss')"

    # Check if infrastructure already exists (idempotency)
    $existingOutputs = Get-DeploymentOutputs -ResourceGroup $ResourceGroupName -DeploymentNamePattern "stax-mcp-infra"

    if ($existingOutputs) {
        Write-Status "Infrastructure deployment found. Updating if needed..." -Type Info
    }

    Invoke-WithRetry -OperationName "Infrastructure Deployment" -ScriptBlock {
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
            throw "Infrastructure deployment failed"
        }
    }

    # Get and verify infrastructure outputs
    $infraOutputs = Get-DeploymentOutputs -ResourceGroup $ResourceGroupName -DeploymentNamePattern "stax-mcp-infra"

    if (-not $infraOutputs) {
        Write-Status "Failed to retrieve infrastructure outputs" -Type Error
        exit 1
    }

    $registryName = $infraOutputs.containerRegistryName.value
    $registryServer = $infraOutputs.containerRegistryLoginServer.value
    $containerAppEnvId = $infraOutputs.containerAppEnvId.value
    $appInsightsConnectionString = $infraOutputs.applicationInsightsConnectionString.value
    $keyVaultUrl = $infraOutputs.keyVaultUrl.value
    $keyVaultName = $infraOutputs.keyVaultName.value
    $redisCacheName = $infraOutputs.redisCacheName.value
    $redisCacheHostName = $infraOutputs.redisCacheHostName.value
    $redisCacheSslPort = $infraOutputs.redisCacheSslPort.value

    # Verify critical resources exist
    Write-Status "Verifying infrastructure resources..." -Type Info

    $verifications = @(
        @{ Type = "Microsoft.ContainerRegistry/registries"; Name = $registryName; Display = "Container Registry" },
        @{ Type = "Microsoft.KeyVault/vaults"; Name = $keyVaultName; Display = "Key Vault" },
        @{ Type = "Microsoft.App/managedEnvironments"; Name = "stax-mcp-$Environment-env"; Display = "Container App Environment" },
        @{ Type = "Microsoft.Cache/redisEnterprise"; Name = $redisCacheName; Display = "Redis Cache" }
    )

    foreach ($verification in $verifications) {
        if (Test-AzureResource -ResourceType $verification.Type -ResourceName $verification.Name -ResourceGroup $ResourceGroupName) {
            Write-Status "$($verification.Display): ✓" -Type Success
        }
        else {
            Write-Status "$($verification.Display): ✗ Not found" -Type Error
            Write-Status "  Resource Type: $($verification.Type)" -Type Info
            Write-Status "  Resource Name: $($verification.Name)" -Type Info
            $deploymentState.OverallSuccess = $false
        }
    }

    if (-not $deploymentState.OverallSuccess) {
        Write-Status "Infrastructure verification failed - one or more resources not found" -Type Error
        Write-Status "Check the deployment logs above for details" -Type Info
        exit 1
    }

    $deploymentState.InfrastructureDeployed = $true

    Write-Status "Registry: $registryServer"
    Write-Status "Key Vault: $keyVaultUrl"
    Write-Status "Redis Cache: $redisCacheHostName"

    if ($InfrastructureOnly) {
        Write-Status "Infrastructure-only deployment completed" -Type Success
        Write-Status "Next: Build and push container image, then run with -AppOnly" -Type Info
        exit 0
    }
}
else {
    # Retrieve existing infrastructure outputs
    Write-Status "Retrieving existing infrastructure..." -Type Info

    $infraOutputs = Get-DeploymentOutputs -ResourceGroup $ResourceGroupName -DeploymentNamePattern "stax-mcp-infra"

    if (-not $infraOutputs) {
        Write-Status "No infrastructure deployment found" -Type Error
        Write-Status "Run without -AppOnly or -RbacOnly first" -Type Info
        exit 1
    }

    $registryName = $infraOutputs.containerRegistryName.value
    $registryServer = $infraOutputs.containerRegistryLoginServer.value
    $containerAppEnvId = $infraOutputs.containerAppEnvId.value
    $appInsightsConnectionString = $infraOutputs.applicationInsightsConnectionString.value
    $keyVaultUrl = $infraOutputs.keyVaultUrl.value
    $keyVaultName = $infraOutputs.keyVaultName.value
    $redisCacheName = $infraOutputs.redisCacheName.value
    $redisCacheHostName = $infraOutputs.redisCacheHostName.value
    $redisCacheSslPort = $infraOutputs.redisCacheSslPort.value

    Write-Status "Infrastructure outputs retrieved" -Type Success
}

# =============================================================================
# STEP 3: BUILD & PUSH CONTAINER IMAGE
# =============================================================================

if (-not $SkipImageBuild -and -not $RbacOnly) {
    Write-Status "Build & Push Container Image" -Type Section

    # Login to ACR
    Invoke-WithRetry -OperationName "ACR Login" -ScriptBlock {
        az acr login --name $registryName --output none 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "ACR login failed - ensure Azure CLI is authenticated and you have access to the registry"
        }
    }

    # Build and push image using ACR native build (correct platform)
    $imageName = "stax-mcp"
    $fullImageName = "${registryServer}/${imageName}:${ContainerImageTag}"

    Write-Status "Building image: $fullImageName" -Type Info
    Write-Status "Platform: linux/amd64 (native Azure build)"

    $originalLocation = Get-Location
    try {
        Push-Location ..\..
        Invoke-WithRetry -OperationName "Container Image Build" -MaxAttempts 2 -ScriptBlock {
            # ACR build outputs warnings to stderr which PowerShell treats as errors
            # Capture both stdout and stderr, then check exit code
            Write-Host "Building container image '${imageName}:$ContainerImageTag' using ACR..." -ForegroundColor Cyan

            # Temporarily allow az acr build warnings without failing
            $previousErrorActionPreference = $ErrorActionPreference
            $ErrorActionPreference = "Continue"

            try {
                az acr build `
                    --registry $registryName `
                    --image "${imageName}:$ContainerImageTag" `
                    --platform linux/amd64 `
                    --file Dockerfile `
                    . `
                    --output table

                if ($LASTEXITCODE -ne 0) {
                    throw "Image build failed with exit code $LASTEXITCODE"
                }
            }
            finally {
                $ErrorActionPreference = $previousErrorActionPreference
            }            # Display the output
            $buildOutput | ForEach-Object { Write-Host $_ }

            if ($LASTEXITCODE -ne 0) {
                throw "Image build failed with exit code $LASTEXITCODE"
            }
        } -VerificationBlock {
            # Verify image exists in registry
            $manifest = az acr repository show `
                --name $registryName `
                --image "${imageName}:$ContainerImageTag" `
                --query "name" `
                --output tsv 2>$null

            return ($LASTEXITCODE -eq 0 -and $manifest)
        }

        $deploymentState.ImageBuilt = $true
        Write-Status "Container image built and verified in registry" -Type Success
    }
    catch {
        Write-Status "Image build failed: $_" -Type Error
        throw
    }
    finally {
        Pop-Location
        Set-Location $originalLocation
    }
}

# =============================================================================
# STEP 4: APPLICATION DEPLOYMENT
# =============================================================================

if (-not $RbacOnly) {
    Write-Status "Application Deployment" -Type Section

    # Use init container strategy: deploy with public image first
    # This avoids chicken-and-egg problem with RBAC permissions
    $containerImage = "mcr.microsoft.com/azuredocs/containerapps-helloworld:latest"

    # Check if app already exists
    $existingApp = az containerapp show `
        --name "stax-mcp-$Environment-app" `
        --resource-group $ResourceGroupName `
        --query "name" `
        --output tsv 2>$null

    if ($existingApp) {
        Write-Status "Container App already exists. Will update in later step." -Type Info

        # Get existing app outputs
        $appOutputs = Get-DeploymentOutputs -ResourceGroup $ResourceGroupName -DeploymentNamePattern "stax-mcp-app"

        if ($appOutputs) {
            $containerAppName = $appOutputs.containerAppName.value
            $containerAppFqdn = $appOutputs.containerAppFqdn.value
            $containerAppPrincipalId = $appOutputs.containerAppPrincipalId.value
            $deploymentState.AppDeployed = $true
        }
        else {
            # Get from resource directly
            $appInfo = az containerapp show `
                --name "stax-mcp-$Environment-app" `
                --resource-group $ResourceGroupName `
                --query "{name:name, fqdn:properties.configuration.ingress.fqdn, principalId:identity.principalId}" `
                --output json | ConvertFrom-Json

            $containerAppName = $appInfo.name
            $containerAppFqdn = $appInfo.fqdn
            $containerAppPrincipalId = $appInfo.principalId
            $deploymentState.AppDeployed = $true
        }
    }
    else {
        Write-Status "Deploying Container App with init container" -Type Info
        Write-Status "Init image: $containerImage"

        $appDeploymentName = "stax-mcp-app-$(Get-Date -Format 'yyyyMMdd-HHmmss')"

        Invoke-WithRetry -OperationName "Container App Deployment" -ScriptBlock {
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
                throw "Container App deployment failed"
            }
        }

        # Get application outputs
        $appOutputs = Get-DeploymentOutputs -ResourceGroup $ResourceGroupName -DeploymentNamePattern "stax-mcp-app"

        if (-not $appOutputs) {
            Write-Status "Failed to retrieve application outputs" -Type Error
            $deploymentState.OverallSuccess = $false
            exit 1
        }

        $containerAppName = $appOutputs.containerAppName.value
        $containerAppFqdn = $appOutputs.containerAppFqdn.value
        $containerAppPrincipalId = $appOutputs.containerAppPrincipalId.value

        # Verify app was created
        if (Test-AzureResource -ResourceType "Microsoft.App/containerApps" -ResourceName $containerAppName -ResourceGroup $ResourceGroupName) {
            Write-Status "Container App created successfully" -Type Success
            $deploymentState.AppDeployed = $true
        }
        else {
            Write-Status "Container App verification failed" -Type Error
            $deploymentState.OverallSuccess = $false
            exit 1
        }
    }

    Write-Status "App Name: $containerAppName"
    Write-Status "FQDN: $containerAppFqdn"
    Write-Status "Managed Identity: $containerAppPrincipalId"
}
else {
    # Get existing app information for RBAC-only deployment
    Write-Status "Retrieving existing Container App information..." -Type Info

    $appOutputs = Get-DeploymentOutputs -ResourceGroup $ResourceGroupName -DeploymentNamePattern "stax-mcp-app"

    if (-not $appOutputs) {
        # Try to get from resource directly
        $appInfo = az containerapp show `
            --name "stax-mcp-$Environment-app" `
            --resource-group $ResourceGroupName `
            --query "{name:name, fqdn:properties.configuration.ingress.fqdn, principalId:identity.principalId}" `
            --output json 2>$null | ConvertFrom-Json

        if (-not $appInfo) {
            Write-Status "No application deployment found" -Type Error
            Write-Status "Run without -RbacOnly first" -Type Info
            exit 1
        }

        $containerAppName = $appInfo.name
        $containerAppFqdn = $appInfo.fqdn
        $containerAppPrincipalId = $appInfo.principalId
    }
    else {
        $containerAppName = $appOutputs.containerAppName.value
        $containerAppFqdn = $appOutputs.containerAppFqdn.value
        $containerAppPrincipalId = $appOutputs.containerAppPrincipalId.value
    }

    Write-Status "Container App information retrieved" -Type Success
}

# =============================================================================
# STEP 5: ROLE ASSIGNMENTS (RBAC)
# =============================================================================

Write-Status "Role Assignments (RBAC)" -Type Section
Write-Status "Granting permissions to managed identity: $containerAppPrincipalId"

# Wait for managed identity propagation
Write-Status "Waiting for managed identity propagation..." -Type Info
Wait-ForResourceReady -ResourceName "Managed Identity" -TimeoutSeconds 60 -CheckIntervalSeconds 5 -CheckBlock {
    # Check if identity can be retrieved
    $principalCheck = az ad sp show --id $containerAppPrincipalId --query "id" --output tsv 2>$null
    return ($LASTEXITCODE -eq 0 -and $principalCheck)
}

$rbacDeploymentName = "stax-mcp-rbac-$(Get-Date -Format 'yyyyMMdd-HHmmss')"

Invoke-WithRetry -OperationName "RBAC Assignment" -ScriptBlock {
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
        throw "RBAC deployment failed"
    }
}

$deploymentState.RbacConfigured = $true
Write-Status "Role assignments created successfully" -Type Success

# =============================================================================
# STEP 5.4: REDIS ENTERPRISE ACCESS POLICY
# =============================================================================

Write-Status "Configuring Redis Enterprise Access Policy" -Type Section

# Assign Redis access policy for managed identity authentication
# Note: Redis Enterprise CLI commands are in preview and emit warnings to stderr
$ErrorActionPreference = "Continue"
try {
    # Check if access policy assignment already exists (suppress preview warnings)
    $existingAssignment = az redisenterprise database access-policy-assignment list `
        --cluster-name $redisCacheName `
        --database-name "default" `
        --resource-group $ResourceGroupName `
        --query "[?user.objectId=='$containerAppPrincipalId'].name" `
        --output tsv 2>$null

    if ($existingAssignment) {
        Write-Status "Redis access policy already assigned to managed identity: $existingAssignment" -Type Info
    }
    else {
        # Create access policy assignment
        Write-Status "Assigning Redis 'default' access policy to managed identity..." -Type Info

        # Generate unique assignment name (alphanumeric only, max 60 chars)
        $assignmentName = "staxmcp$($Environment)access"

        # Create the assignment (suppress preview warnings, only check exit code)
        $output = az redisenterprise database access-policy-assignment create `
            --name $assignmentName `
            --access-policy-name "default" `
            --cluster-name $redisCacheName `
            --database-name "default" `
            --resource-group $ResourceGroupName `
            --object-id $containerAppPrincipalId `
            --output json 2>&1

        # Check if creation succeeded (exit code 0 means success, even with preview warnings)
        if ($LASTEXITCODE -eq 0) {
            Write-Status "Redis access policy assigned successfully" -Type Success
        }
        elseif ($output -match "already exists" -or $output -match "AlreadyExists") {
            Write-Status "Redis access policy already exists (OK)" -Type Info
        }
        else {
            Write-Status "Warning: Redis access policy assignment returned non-zero exit code, but may have succeeded" -Type Warning
            Write-Status "This is often caused by Azure CLI preview feature warnings" -Type Info
        }
    }
}
catch {
    Write-Status "Note: Redis access policy configuration encountered an issue (may be non-critical)" -Type Warning
    Write-Status "Error: $_" -Type Info
}
finally {
    $ErrorActionPreference = "Stop"
}

# =============================================================================
# STEP 5.5: VALIDATE KEY VAULT SECRETS
# =============================================================================

Write-Status "Validating Key Vault Secrets" -Type Section

# Wait for Key Vault RBAC propagation
Write-Status "Waiting for Key Vault RBAC propagation..." -Type Info
Start-Sleep -Seconds 60

# Check if managed identity can access Key Vault
$staxApiKeySecretName = "stax-readonly-api-key"

Write-Status "Verifying managed identity ($containerAppPrincipalId) has Key Vault access..." -Type Info

Invoke-WithRetry -OperationName "Validate Managed Identity Key Vault Access" -MaxAttempts 3 -DelaySeconds 10 -ScriptBlock {
    # Get the Key Vault resource ID
    $keyVaultResourceId = az keyvault show `
        --name $keyVaultName `
        --resource-group $ResourceGroupName `
        --query "id" `
        --output tsv

    if ([string]::IsNullOrEmpty($keyVaultResourceId)) {
        throw "Could not retrieve Key Vault resource ID"
    }

    # Verify the role assignment exists for the managed identity
    $roleAssignment = az role assignment list `
        --assignee $containerAppPrincipalId `
        --scope $keyVaultResourceId `
        --role "Key Vault Secrets User" `
        --query "[0].id" `
        --output tsv

    if ([string]::IsNullOrEmpty($roleAssignment)) {
        throw "Managed identity does not have Key Vault Secrets User role assigned"
    }

    Write-Status "✓ Managed identity has Key Vault Secrets User role" -Type Success
}# Try to check if secret exists (non-blocking if user doesn't have access)
Write-Status "Checking for required secret: $staxApiKeySecretName in $keyVaultName" -Type Info

$secretExists = $false
$previousErrorActionPreference = $ErrorActionPreference
$ErrorActionPreference = "Continue"

try {
    $secretCheck = az keyvault secret show `
        --vault-name $keyVaultName `
        --name $staxApiKeySecretName `
        --query "name" `
        --output tsv 2>$null

    if ($LASTEXITCODE -eq 0 -and $secretCheck) {
        $secretExists = $true
        Write-Status "✓ Secret '$staxApiKeySecretName' exists in Key Vault" -Type Success
    }
    else {
        Write-Status "⚠ Could not verify secret existence (may require manual verification)" -Type Warning
    }
}
catch {
    Write-Status "⚠ Could not verify secret existence (user may lack Key Vault read permissions)" -Type Warning
    Write-Status "  Managed identity has proper access - verification skipped" -Type Info
}
finally {
    $ErrorActionPreference = $previousErrorActionPreference
}

if (-not $secretExists) {
    Write-Status "IMPORTANT: Stax API key secret may be missing!" -Type Warning
    Write-Status "The application requires this secret to function." -Type Warning
    Write-Host ""
    Write-Status "To create the secret, run:" -Type Info
    Write-Status "  az keyvault secret set --vault-name $keyVaultName --name $staxApiKeySecretName --value '<your-stax-api-key>'" -Type Info
    Write-Host ""
    Write-Status "After creating the secret, the application will automatically retrieve it using its managed identity." -Type Info
    Write-Status "No redeployment is needed - just restart the Container App:" -Type Info
    Write-Status "  az containerapp revision restart --name $containerAppName --resource-group $ResourceGroupName" -Type Info
    Write-Host ""
    Write-Status "Continuing with deployment (managed identity has proper Key Vault access)..." -Type Info
}

# Configure Container App to use system identity for ACR authentication
Write-Status "Configuring Container App registry authentication..." -Type Info

Invoke-WithRetry -OperationName "Registry Configuration" -MaxAttempts 2 -ScriptBlock {
    $previousErrorActionPreference = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        az containerapp registry set `
            --name $containerAppName `
            --resource-group $ResourceGroupName `
            --server $registryServer `
            --identity system `
            --output none

        if ($LASTEXITCODE -ne 0) {
            throw "Registry configuration failed"
        }
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }
}

Write-Status "Registry configured to use system-assigned identity" -Type Success

# =============================================================================
# STEP 6: UPDATE TO APPLICATION IMAGE
# =============================================================================

if (-not $AppOnly -and -not $RbacOnly -and -not $SkipImageBuild) {
    Write-Status "Update to Application Image" -Type Section

    $actualImage = "$registryServer/stax-mcp:$ContainerImageTag"
    Write-Status "Updating Container App to: $actualImage"

    # Build Redis connection string
    # For Redis Enterprise with managed identity, the connection string should NOT include credentials
    # The application uses ConfigureForAzureWithTokenCredentialAsync to authenticate via managed identity
    $redisConnectionString = "${redisCacheHostName}:${redisCacheSslPort},ssl=True,abortConnect=False"

    # Wait for RBAC propagation before attempting update
    Write-Status "Waiting for RBAC propagation..." -Type Info
    Start-Sleep -Seconds 30

    # Update container app with retry logic for RBAC propagation
    Invoke-WithRetry -OperationName "Container App Update" -MaxAttempts $MaxRetries -DelaySeconds 45 -ScriptBlock {
        # First, ensure ingress is configured correctly
        $previousErrorActionPreference = $ErrorActionPreference
        $ErrorActionPreference = "Continue"

        $ingressError = $null
        try {
            az containerapp ingress update `
                --name $containerAppName `
                --resource-group $ResourceGroupName `
                --target-port 8080 `
                --output none 2>&1 | Out-Null
        }
        catch {
            $ingressError = $_
        }
        finally {
            $ErrorActionPreference = $previousErrorActionPreference
        }

        # Only throw if ingress update actually failed (not just warnings)
        if ($LASTEXITCODE -ne 0 -and $ingressError) {
            throw "Ingress update failed: $ingressError"
        }

        # Update the container image and environment variables
        # The Stax API key is retrieved by the application at runtime from Key Vault using managed identity
        # Use unique revision suffix to guarantee new revision creation even with same image tag
        $revisionSuffix = "deploy-$(Get-Date -Format 'MMddHHmm')"

        $ErrorActionPreference = "Continue"
        $updateResult = az containerapp update `
            --name $containerAppName `
            --resource-group $ResourceGroupName `
            --revision-suffix $revisionSuffix `
            --image $actualImage `
            --set-env-vars `
                ASPNETCORE_ENVIRONMENT=$Environment `
                "ApplicationInsights__ConnectionString=$appInsightsConnectionString" `
                "KeyVault__Url=$keyVaultUrl" `
                "Redis__ConnectionString=$redisConnectionString" `
            --output json 2>&1 | Where-Object { $_ -notmatch '^(Running|\\|/|\||-|\s)+\.\.' }
        $ErrorActionPreference = "Stop"

        # Check exit code first
        if ($LASTEXITCODE -ne 0) {
            $errorMsg = if ($updateResult) { $updateResult -join "`n" } else { "Unknown error" }
            throw "Container App update failed with exit code $LASTEXITCODE`: $errorMsg"
        }

        # Filter out progress indicators and combine JSON
        $jsonText = ($updateResult | Where-Object { $_ -match '^\s*[\{\[]' -or $_ -match '^\s*"' -or $_ -match '^\s*\}' -or $_ -match '^\s*\]' }) -join "`n"

        # Check if update succeeded by parsing JSON output
        try {
            if ($jsonText) {
                $parsedResult = $jsonText | ConvertFrom-Json -ErrorAction Stop
                if (-not $parsedResult.properties) {
                    throw "Update returned invalid response"
                }
            }
        }
        catch {
            # Check for RBAC propagation issues
            if ($jsonText -match "UNAUTHORIZED|authentication required|not authorized|Forbidden") {
                throw "RBAC permissions not yet propagated - retrying..."
            }
            else {
                # If JSON parsing fails but exit code was 0, verify the update succeeded
                Write-Status "Verifying update (JSON parse issue)..." -Type Info
                Start-Sleep -Seconds 5
            }
        }
    } -VerificationBlock {
        # Verify the image was updated
        $currentImage = az containerapp show `
            --name $containerAppName `
            --resource-group $ResourceGroupName `
            --query "properties.template.containers[0].image" `
            --output tsv 2>$null

        return ($currentImage -eq $actualImage)
    }

    $deploymentState.AppUpdated = $true
    Write-Status "Container App updated successfully" -Type Success

    # Wait for app to be ready
    Wait-ForResourceReady -ResourceName "Container App" -TimeoutSeconds 90 -CheckIntervalSeconds 10 -CheckBlock {
        $provisioningState = az containerapp show `
            --name $containerAppName `
            --resource-group $ResourceGroupName `
            --query "properties.provisioningState" `
            --output tsv 2>$null

        return ($provisioningState -eq "Succeeded")
    }
}


# =============================================================================
# STEP 7: HEALTH CHECK AND VALIDATION
# =============================================================================

if ($deploymentState.AppUpdated -or $AppOnly) {
    Write-Status "Health Check and Validation" -Type Section

    Write-Status "Waiting for application to stabilize..." -Type Info
    Start-Sleep -Seconds 30

    $healthUrl = "https://$containerAppFqdn/health/ready"
    Write-Status "Testing health endpoint: $healthUrl"

    $healthCheckPassed = $false
    $maxHealthChecks = 6

    for ($i = 1; $i -le $maxHealthChecks; $i++) {
        try {
            Write-Status "Health check attempt $i of $maxHealthChecks..." -Type Info
            $response = Invoke-WebRequest -Uri $healthUrl -Method Get -TimeoutSec 10 -UseBasicParsing -ErrorAction Stop

            if ($response.StatusCode -eq 200) {
                Write-Status "Health check passed! Application is healthy." -Type Success
                $healthCheckPassed = $true
                break
            }
        }
        catch {
            if ($i -lt $maxHealthChecks) {
                Write-Status "Health check failed, retrying in 15 seconds..." -Type Warning
                Start-Sleep -Seconds 15
            }
        }
    }

    if (-not $healthCheckPassed) {
        Write-Status "Health check did not pass within expected time" -Type Warning
        Write-Status "Application may still be starting. Manual verification recommended:" -Type Info
        Write-Status "  $healthUrl"
        $deploymentState.OverallSuccess = $false
    }
}

# =============================================================================
# DEPLOYMENT SUMMARY
# =============================================================================

Write-Status "Deployment Summary" -Type Section

if ($deploymentState.OverallSuccess) {
    Write-Host ""
    Write-Host "$('=' * 70)" -ForegroundColor Green
    Write-Host " DEPLOYMENT COMPLETED SUCCESSFULLY!" -ForegroundColor Green
    Write-Host "$('=' * 70)" -ForegroundColor Green
    Write-Host ""
}
else {
    Write-Host ""
    Write-Host "$('=' * 70)" -ForegroundColor Yellow
    Write-Host " DEPLOYMENT COMPLETED WITH WARNINGS" -ForegroundColor Yellow
    Write-Host "$('=' * 70)" -ForegroundColor Yellow
    Write-Host ""
}

# Display deployment status
Write-Host "Deployment Status:" -ForegroundColor Cyan
if ($deploymentState.InfrastructureDeployed) {
    Write-Status "Infrastructure: ✓" -Type Success
}
elseif (-not $AppOnly -and -not $RbacOnly) {
    Write-Status "Infrastructure: ✗" -Type Error
}

if ($deploymentState.ImageBuilt) {
    Write-Status "Image Build: ✓" -Type Success
}
elseif (-not $SkipImageBuild -and -not $RbacOnly -and -not $AppOnly) {
    Write-Status "Image Build: ✗" -Type Error
}

if ($deploymentState.AppDeployed) {
    Write-Status "App Deployment: ✓" -Type Success
}
elseif (-not $RbacOnly) {
    Write-Status "App Deployment: ✗" -Type Error
}

if ($deploymentState.RbacConfigured) {
    Write-Status "RBAC Configuration: ✓" -Type Success
}
else {
    Write-Status "RBAC Configuration: ✗" -Type Error
}

if ($deploymentState.AppUpdated) {
    Write-Status "App Update: ✓" -Type Success
}
elseif (-not $SkipImageBuild -and -not $AppOnly -and -not $RbacOnly) {
    Write-Status "App Update: ✗" -Type Error
}

Write-Host ""
Write-Host "Resource Information:" -ForegroundColor Cyan
Write-Host "  Application URL:      https://$containerAppFqdn" -ForegroundColor White
Write-Host "  Resource Group:       $ResourceGroupName" -ForegroundColor White
Write-Host "  Container Registry:   $registryServer" -ForegroundColor White
Write-Host "  Key Vault:            $keyVaultUrl" -ForegroundColor White
Write-Host "  Redis Cache:          $redisCacheHostName" -ForegroundColor White

Write-Host ""
Write-Host "Configuration Summary:" -ForegroundColor Cyan
Write-Host "  Environment Variables:" -ForegroundColor White
Write-Host "    ASPNETCORE_ENVIRONMENT:               $Environment" -ForegroundColor Gray
Write-Host "    ApplicationInsights__ConnectionString: ***configured***" -ForegroundColor Gray
Write-Host "    KeyVault__Url:                        $keyVaultUrl" -ForegroundColor Gray
Write-Host "    Redis__ConnectionString:              ***configured***" -ForegroundColor Gray
Write-Host "" -ForegroundColor White
Write-Host "  Key Vault Secrets (retrieved at runtime by app):" -ForegroundColor White
if ($secretExists) {
    Write-Host "    ${staxApiKeySecretName}:                [OK] Available" -ForegroundColor Green
}
else {
    Write-Host "    ${staxApiKeySecretName}:                [MISSING] (app will fail)" -ForegroundColor Red
}

Write-Host ""
Write-Host "Template Files:" -ForegroundColor Cyan
Write-Host "  Infrastructure:       infrastructure.json" -ForegroundColor White
Write-Host "  Application:          app.json" -ForegroundColor White
Write-Host "  Role Assignments:     rbac.json" -ForegroundColor White

Write-Host ""
Write-Host "Deployment Options:" -ForegroundColor Cyan
Write-Host "  Infrastructure only:  .\deploy.ps1 -InfrastructureOnly" -ForegroundColor White
Write-Host "  Application only:     .\deploy.ps1 -AppOnly" -ForegroundColor White
Write-Host "  RBAC only:            .\deploy.ps1 -RbacOnly" -ForegroundColor White
Write-Host "  Skip image build:     .\deploy.ps1 -SkipImageBuild" -ForegroundColor White

Write-Host ""

# Exit with appropriate code
if (-not $deploymentState.OverallSuccess) {
    Write-Status "Review warnings above and verify deployment manually" -Type Warning
    exit 1
}

Write-Status "Deployment completed successfully!" -Type Success
exit 0
