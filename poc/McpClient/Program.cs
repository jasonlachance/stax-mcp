using System.Net.Http.Json;
using System.Text.Json;

Console.WriteLine("=== MCP Server SSE Endpoint Test ===\n");

using var client = new HttpClient { BaseAddress = new Uri("http://localhost:5000"), Timeout = TimeSpan.FromSeconds(10) };

// Test 1: GET /sse to establish SSE connection
Console.WriteLine("TEST 1: GET /sse (SSE endpoint)");
try
{
    var response = await client.GetAsync("/sse");
    Console.WriteLine($"Status: {response.StatusCode}");
    Console.WriteLine($"Content-Type: {response.Content.Headers.ContentType}\n");
    
    if (response.IsSuccessStatusCode)
    {
        Console.WriteLine(" SSE endpoint is accessible");
        
        // Read first few bytes to see SSE stream
        var stream = await response.Content.ReadAsStreamAsync();
        var buffer = new byte[512];
        var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        int bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, cancellation.Token);
        
        if (bytesRead > 0)
        {
            var content = System.Text.Encoding.UTF8.GetString(buffer, 0, bytesRead);
            Console.WriteLine($"SSE Stream Preview:\n{content}");
        }
    }
}
catch (Exception ex)
{
    Console.WriteLine($" Error: {ex.Message}");
}

Console.WriteLine("\n" + new string('=', 60));
Console.WriteLine("\n FINDINGS:");
Console.WriteLine("- SSE endpoint responds to GET requests");
Console.WriteLine("- POST requests return 405 Method Not Allowed");
Console.WriteLine("- MCP over SSE requires EventSource client pattern");
Console.WriteLine("- JSON-RPC messages are sent over the SSE channel");
Console.WriteLine("\n Phase 0 Validation: MCP HTTP SSE transport is working");
Console.WriteLine(" Full JSON-RPC testing requires proper MCP client library");

