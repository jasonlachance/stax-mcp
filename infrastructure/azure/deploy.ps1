# Azure Deployment Script for Stax MCP Server
param(
    [Parameter(Mandatory=$false)]
    [string]$Environment = "dev",

    [Parameter(Mandatory=$false)]
    [string]$Location = "West US 3",

    [Parameter(Mandatory=$false)]
    [string]$ContainerImageTag = "latest",

    [Parameter(Mandatory=$false)]
    [string]$ResourceGroupName
)

# Set default resource group name if not provided
if (-not $ResourceGroupName) {
    $ResourceGroupName = "rg-stax-mcp-$Environment"
}

Write-Host " Deploying Stax MCP Server to Azure" -ForegroundColor Green
Write-Host "Environment: $Environment" -ForegroundColor Yellow
Write-Host "Location: $Location" -ForegroundColor Yellow
Write-Host "Resource Group: $ResourceGroupName" -ForegroundColor Yellow
Write-Host "Container Image Tag: $ContainerImageTag" -ForegroundColor Yellow

# Check if Azure CLI is installed
if (-not (Get-Command az -ErrorAction SilentlyContinue)) {
    Write-Error "Azure CLI is not installed. Please install it first: https://aka.ms/installazurecliwindows"
    exit 1
}

# Login check
$account = az account show --query "name" --output tsv 2>$null
if ($LASTEXITCODE -ne 0) {
    Write-Host " Please login to Azure..." -ForegroundColor Yellow
    az login
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Failed to login to Azure"
        exit 1
    }
}

Write-Host " Logged in to Azure account: $account" -ForegroundColor Green

# Create resource group if it doesnt exist
Write-Host " Creating resource group $ResourceGroupName..." -ForegroundColor Cyan
az group create --name $ResourceGroupName --location $Location --output table
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to create resource group"
    exit 1
}

# Clean up existing role assignments for idempotent deployment
Write-Host " Cleaning up existing role assignments for idempotent deployment..." -ForegroundColor Cyan
# Get all role assignments in the resource group (including resource-scoped ones)
$existingAssignments = az role assignment list --all --resource-group $ResourceGroupName --query "[?principalType=='ServicePrincipal'].id" --output tsv 2>$null
if ($existingAssignments) {
    $assignmentCount = ($existingAssignments | Measure-Object).Count
    Write-Host "   Found $assignmentCount role assignment(s) to remove" -ForegroundColor Gray
    $existingAssignments | ForEach-Object {
        Write-Host "   Removing: $_" -ForegroundColor Gray
        az role assignment delete --ids $_ 2>$null | Out-Null
    }
    Write-Host " Cleaned up existing role assignments" -ForegroundColor Green
} else {
    Write-Host " No existing role assignments to clean up" -ForegroundColor Gray
}

# Deploy ARM template
Write-Host " Deploying infrastructure..." -ForegroundColor Cyan
$deploymentName = "stax-mcp-deployment-$(Get-Date -Format 'yyyyMMdd-HHmmss')"

az deployment group create `
    --resource-group $ResourceGroupName `
    --template-file "template.json" `
    --parameters "parameters.json" `
    --parameters environment=$Environment containerImageTag=$ContainerImageTag `
    --name $deploymentName `
    --output table

if ($LASTEXITCODE -ne 0) {
    Write-Error "Deployment failed"
    exit 1
}

# Get deployment outputs
Write-Host " Getting deployment outputs..." -ForegroundColor Cyan
$outputs = az deployment group show --resource-group $ResourceGroupName --name $deploymentName --query "properties.outputs" --output json | ConvertFrom-Json

if ($outputs) {
    Write-Host " Deployment completed successfully!" -ForegroundColor Green
    Write-Host ""
    Write-Host " Application URL: https://$($outputs.containerAppFqdn.value)" -ForegroundColor Yellow
    Write-Host " Container Registry: $($outputs.containerRegistryLoginServer.value)" -ForegroundColor Yellow
    Write-Host " Application Insights: $($outputs.applicationInsightsConnectionString.value)" -ForegroundColor Yellow
    Write-Host " Key Vault URL: $($outputs.keyVaultUrl.value)" -ForegroundColor Yellow
    Write-Host ""

    # Validate deployment health
    Write-Host " Validating deployment health..." -ForegroundColor Cyan
    Write-Host "Waiting 30 seconds for application to start..." -ForegroundColor Gray
    Start-Sleep -Seconds 30

    $healthUrl = "https://$($outputs.containerAppFqdn.value)/health/ready"
    try {
        $response = Invoke-WebRequest -Uri $healthUrl -Method Get -TimeoutSec 10 -ErrorAction Stop
        if ($response.StatusCode -eq 200) {
            Write-Host " Health check passed!" -ForegroundColor Green
        }
    } catch {
        Write-Warning "Health check failed or application still starting: $_"
        Write-Host "Manual verification recommended: $healthUrl" -ForegroundColor Yellow
    }

    Write-Host ""
    Write-Host "Next steps:" -ForegroundColor Cyan
    Write-Host "1. Build and push your container image to the registry" -ForegroundColor White
    Write-Host "2. Configure secrets in Key Vault" -ForegroundColor White
    Write-Host "3. Update container app with the new image" -ForegroundColor White
} else {
    Write-Warning "Could not retrieve deployment outputs"
}
