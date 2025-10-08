using System.ComponentModel;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);

// Add MCP server with HTTP SSE transport
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

var app = builder.Build();

// Map MCP endpoint
app.MapMcp();

app.Run();

/// <summary>
/// Simple echo tool for MCP SDK validation
/// </summary>
[McpServerToolType]
public static class EchoTool
{
    /// <summary>
    /// Echoes the provided message back to the caller
    /// </summary>
    /// <param name="message">The message to echo</param>
    /// <returns>The same message that was provided</returns>
    [McpServerTool]
    [Description("Echoes the provided message back to the caller")]
    public static string Echo(
        [Description("The message to echo")] 
        string message)
    {
        return $"Echo: {message}";
    }
}
