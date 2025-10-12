using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.WriteLine("=== MCP Server GetTransaction Tool Test ===\n");

var baseUrl = "http://localhost:5268";
using var client = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(30) };

// MCP HTTP transport requires these Accept headers
client.DefaultRequestHeaders.Add("Accept", "application/json, text/event-stream");

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    WriteIndented = true
};

// Test 1: Initialize MCP session
Console.WriteLine("TEST 1: Initialize MCP Session");
Console.WriteLine(new string('-', 60));
try
{
    var initRequest = new
    {
        jsonrpc = "2.0",
        id = 1,
        method = "initialize",
        @params = new
        {
            protocolVersion = "2024-11-05",
            capabilities = new { },
            clientInfo = new
            {
                name = "McpClient",
                version = "1.0.0"
            }
        }
    };

    var json = JsonSerializer.Serialize(initRequest, jsonOptions);
    Console.WriteLine($"Request:\n{json}\n");

    var response = await client.PostAsync("/mcp",
        new StringContent(json, Encoding.UTF8, "application/json"));

    Console.WriteLine($"Status: {response.StatusCode}");
    var responseContent = await response.Content.ReadAsStringAsync();
    Console.WriteLine($"Response:\n{responseContent}\n");
}
catch (Exception ex)
{
    Console.WriteLine($"❌ Error: {ex.Message}\n");
}

// Test 2: List available tools
Console.WriteLine("\nTEST 2: List Available Tools");
Console.WriteLine(new string('-', 60));
try
{
    var listRequest = new
    {
        jsonrpc = "2.0",
        id = 2,
        method = "tools/list"
    };

    var json = JsonSerializer.Serialize(listRequest, jsonOptions);
    Console.WriteLine($"Request:\n{json}\n");

    var response = await client.PostAsync("/mcp",
        new StringContent(json, Encoding.UTF8, "application/json"));

    Console.WriteLine($"Status: {response.StatusCode}");
    var responseContent = await response.Content.ReadAsStringAsync();
    
    // Pretty print JSON response
    try
    {
        var doc = JsonDocument.Parse(responseContent);
        var prettyJson = JsonSerializer.Serialize(doc, jsonOptions);
        Console.WriteLine($"Response:\n{prettyJson}\n");
    }
    catch
    {
        Console.WriteLine($"Response:\n{responseContent}\n");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"❌ Error: {ex.Message}\n");
}

// Test 3: Call GetTransaction tool with a test transaction ID
Console.WriteLine("\nTEST 3: Call get_transaction Tool");
Console.WriteLine(new string('-', 60));
try
{
    var callRequest = new
    {
        jsonrpc = "2.0",
        id = 3,
        method = "tools/call",
        @params = new
        {
            name = "get_transaction",
            arguments = new
            {
                transactionId = "txn_test_12345"
            }
        }
    };

    var json = JsonSerializer.Serialize(callRequest, jsonOptions);
    Console.WriteLine($"Request:\n{json}\n");

    var response = await client.PostAsync("/mcp",
        new StringContent(json, Encoding.UTF8, "application/json"));

    Console.WriteLine($"Status: {response.StatusCode}");
    var responseContent = await response.Content.ReadAsStringAsync();
    
    // Pretty print JSON response
    try
    {
        var doc = JsonDocument.Parse(responseContent);
        var prettyJson = JsonSerializer.Serialize(doc, jsonOptions);
        Console.WriteLine($"Response:\n{prettyJson}\n");
    }
    catch
    {
        Console.WriteLine($"Response:\n{responseContent}\n");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"❌ Error: {ex.Message}\n");
}

// Test 4: Call GetTransaction with empty transaction ID (test validation)
Console.WriteLine("\nTEST 4: Call get_transaction with Invalid Input (Validation Test)");
Console.WriteLine(new string('-', 60));
try
{
    var callRequest = new
    {
        jsonrpc = "2.0",
        id = 4,
        method = "tools/call",
        @params = new
        {
            name = "get_transaction",
            arguments = new
            {
                transactionId = ""
            }
        }
    };

    var json = JsonSerializer.Serialize(callRequest, jsonOptions);
    Console.WriteLine($"Request:\n{json}\n");

    var response = await client.PostAsync("/mcp",
        new StringContent(json, Encoding.UTF8, "application/json"));

    Console.WriteLine($"Status: {response.StatusCode}");
    var responseContent = await response.Content.ReadAsStringAsync();
    
    // Pretty print JSON response
    try
    {
        var doc = JsonDocument.Parse(responseContent);
        var prettyJson = JsonSerializer.Serialize(doc, jsonOptions);
        Console.WriteLine($"Response:\n{prettyJson}\n");
    }
    catch
    {
        Console.WriteLine($"Response:\n{responseContent}\n");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"❌ Error: {ex.Message}\n");
}

Console.WriteLine("\n" + new string('=', 60));
Console.WriteLine("\n✅ TESTING COMPLETE");
Console.WriteLine("\nExpected Results:");
Console.WriteLine("- Initialize: Should return server capabilities");
Console.WriteLine("- Tools/List: Should show get_transaction tool");
Console.WriteLine("- Tools/Call (valid ID): Should return transaction data or 404 error");
Console.WriteLine("- Tools/Call (empty ID): Should return validation error");
Console.WriteLine("\n" + new string('=', 60));

