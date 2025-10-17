#!/usr/bin/env pwsh
param(
    [Parameter(Mandatory = $true)]
    [string]$Environment,
    
    [Parameter(Mandatory = $false)]
    [string]$ResourceGroup = "stax-mcp-$Environment-rg",
    
    [Parameter(Mandatory = $false)]
    [string]$AppName = "stax-mcp-$Environment-app"
)

Write-Host " Validating StaxMcp deployment in environment: $Environment" -ForegroundColor Green

# Check Azure CLI login
try {
    $account = az account show --query name -o tsv
    Write-Host " Authenticated as: $account" -ForegroundColor Green
}
catch {
    Write-Error " Not logged into Azure CLI. Run 'az login' first."
    exit 1
}

# Validate resource group exists
Write-Host " Checking resource group: $ResourceGroup"
$rgExists = az group exists --name $ResourceGroup
if ($rgExists -eq "false") {
    Write-Error " Resource group $ResourceGroup does not exist"
    exit 1
}
Write-Host " Resource group exists" -ForegroundColor Green

# Check Container App status
Write-Host " Checking Container App: $AppName"
try {
    $appStatus = az containerapp show --name $AppName --resource-group $ResourceGroup --query "properties.provisioningState" -o tsv
    if ($appStatus -eq "Succeeded") {
        Write-Host " Container App is provisioned successfully" -ForegroundColor Green
        
        # Get app URL
        $appUrl = az containerapp show --name $AppName --resource-group $ResourceGroup --query "properties.configuration.ingress.fqdn" -o tsv
        if ($appUrl) {
            $fullUrl = "https://$appUrl"
            Write-Host " Application URL: $fullUrl" -ForegroundColor Cyan
            
            # Test health endpoint
            Write-Host " Testing health endpoint..."
            try {
                $healthResponse = Invoke-RestMethod -Uri "$fullUrl/health" -TimeoutSec 10
                if ($healthResponse.status -eq "Healthy") {
                    Write-Host " Health check passed" -ForegroundColor Green
                } else {
                    Write-Warning " Health check returned: $($healthResponse.status)"
                }
            }
            catch {
                Write-Warning " Health endpoint not responding: $($_.Exception.Message)"
            }
        }
    } else {
        Write-Warning " Container App status: $appStatus"
    }
}
catch {
    Write-Error " Failed to get Container App status: $($_.Exception.Message)"
}

# Check Redis Cache
Write-Host " Checking Redis Cache"
try {
    $redisName = "stax-mcp-$Environment-redis"
    $redisStatus = az redis show --name $redisName --resource-group $ResourceGroup --query "provisioningState" -o tsv 2>$null
    if ($redisStatus -eq "Succeeded") {
        Write-Host " Redis Cache is running" -ForegroundColor Green
    } else {
        Write-Warning " Redis Cache status: $redisStatus"
    }
}
catch {
    Write-Warning " Redis Cache not found or inaccessible"
}

# Check Key Vault
Write-Host " Checking Key Vault"
try {
    $kvName = "stax-mcp-$Environment-kv"
    $kvStatus = az keyvault show --name $kvName --resource-group $ResourceGroup --query "properties.provisioningState" -o tsv 2>$null
    if ($kvStatus -eq "Succeeded") {
        Write-Host " Key Vault is accessible" -ForegroundColor Green
    } else {
        Write-Warning " Key Vault status: $kvStatus"
    }
}
catch {
    Write-Warning " Key Vault not found or inaccessible"
}

# Check Application Insights
Write-Host " Checking Application Insights"
try {
    $aiName = "stax-mcp-$Environment-ai"
    $aiStatus = az monitor app-insights component show --app $aiName --resource-group $ResourceGroup --query "provisioningState" -o tsv 2>$null
    if ($aiStatus -eq "Succeeded") {
        Write-Host " Application Insights is configured" -ForegroundColor Green
    } else {
        Write-Warning " Application Insights status: $aiStatus"
    }
}
catch {
    Write-Warning " Application Insights not found or inaccessible"
}

# Get recent logs
Write-Host " Retrieving recent application logs..."
try {
    $logs = az containerapp logs show --name $AppName --resource-group $ResourceGroup --tail 10 --follow $false 2>$null
    if ($logs) {
        Write-Host " Recent logs:" -ForegroundColor Cyan
        $logs | ForEach-Object { Write-Host "  $_" -ForegroundColor Gray }
    }
}
catch {
    Write-Warning " Unable to retrieve logs"
}

Write-Host ""
Write-Host " Validation complete!" -ForegroundColor Green
Write-Host " For detailed monitoring, visit Azure Portal and check Application Insights dashboards" -ForegroundColor Cyan
