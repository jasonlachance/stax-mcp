# End-to-End Testing for Stax MCP Server

This directory contains an MCP client application for testing the deployed Stax MCP Server.

## Prerequisites

- .NET 8.0 SDK
- Access to the deployed Azure Container App

## Configuration

The client automatically connects to the Azure deployment:

```text
https://stax-mcp-dev-app.orangepond-76c4704e.westus3.azurecontainerapps.io
```

To test against a different endpoint, set the `MCP_SERVER_URL` environment variable:

```powershell
$env:MCP_SERVER_URL = "http://localhost:5268"
dotnet run
```

## Running the Tests

From the `poc/McpClient` directory:

```powershell
dotnet run
```

## Test Coverage

The test suite validates:

### 1. MCP Protocol Tests

- **Initialize**: Establishes MCP session with server capabilities
- **Tools/List**: Retrieves all available MCP tools

### 2. Transaction Tools

- **get_transaction**: Retrieves a specific transaction by ID
  - Tests valid transaction ID (may return 404 if not found)
  - Tests empty transaction ID (validates error handling)
- **list_transactions**: Retrieves paginated list of transactions
- **get_payment_summary**: Generates payment statistics summary

### 3. Customer Tools

- **list_customers**: Retrieves paginated list of customers

## Expected Behaviors

### Successful Responses

All successful tool calls return:

- `jsonrpc`: `2.0`
- `id`: Request ID
- `result`: Tool execution result

### Error Responses

Errors return standard JSON-RPC error format:

- `jsonrpc`: `2.0`
- `id`: Request ID
- `error`: Error details (code, message)

## Sample Output

```text
=== MCP Server End-to-End Testing ===

Testing endpoint: https://stax-mcp-dev-app.orangepond-76c4704e.westus3.azurecontainerapps.io

### TEST 1: Initialize MCP Session
------------------------------------------------------------

Request:
{
  \"jsonrpc\": \"2.0\",
  \"id\": 1,
  \"method\": \"initialize\",
  \"params\": {
    \"protocolVersion\": \"2024-11-05\",
    \"capabilities\": {},
    \"clientInfo\": {
      \"name\": \"McpClient\",
      \"version\": \"1.0.0\"
    }
  }
}

Status: OK
Response: {...}
```

## Troubleshooting

### Connection Timeout

- Verify the Container App is running and healthy
- Check health endpoints: `/health`, `/health/live`, `/health/ready`
- Verify network connectivity to Azure

### 401 Unauthorized

- Ensure Stax API key is configured in Key Vault
- Verify managed identity has Key Vault permissions

### 500 Internal Server Error

- Check Container App logs: `az containerapp logs show --name stax-mcp-dev-app --resource-group rg-stax-mcp-dev`
- Verify Redis connection is working
- Check Application Insights for detailed errors

## CI/CD Integration

To integrate into automated testing pipelines:

```powershell
# Set the endpoint
$env:MCP_SERVER_URL = "https://stax-mcp-dev-app.orangepond-76c4704e.westus3.azurecontainerapps.io"

# Run tests and capture exit code
cd poc/McpClient
dotnet run
if ($LASTEXITCODE -ne 0) {
    Write-Error "E2E tests failed"
    exit 1
}
```

## Next Steps

- [ ] Add automated assertions for test results
- [ ] Integrate with xUnit for proper test framework
- [ ] Add performance metrics collection
- [ ] Implement test data cleanup
- [ ] Add tests for all remaining MCP tools
