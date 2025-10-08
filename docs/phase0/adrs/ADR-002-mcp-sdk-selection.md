# ADR-002: MCP SDK Selection

**Date:** 2025-10-08  
**Status:** Accepted  
**Decision Makers:** Development Team  
**Tags:** #mcp #sdk #technology-choice

## Context

The Stax MCP Server requires an MCP protocol implementation for .NET. We need to choose between implementing the JSON-RPC protocol from scratch or using an existing SDK.

### Requirements

- Full MCP protocol compliance (JSON-RPC 2.0 over SSE)
- ASP.NET Core integration
- Tool registration and discovery
- JSON Schema generation for parameters
- Active maintenance and community support

## Decision

**Selected SDK:** `ModelContextProtocol.AspNetCore` version 0.4.0-preview.1

**Rationale:**

1. **Official SDK:** Co-developed by Microsoft and Anthropic
2. **ASP.NET Core Integration:** Native middleware and dependency injection support
3. **Attribute-Based:** Clean declarative syntax with `[McpServerToolType]` and `[McpServerTool]`
4. **HTTP SSE Transport:** Built-in SSE endpoint configuration
5. **Active Development:** Regular updates and bug fixes

## POC Validation Results

### Installation
- Package: `ModelContextProtocol.AspNetCore` (NuGet preview)
- Installation: Successful via `dotnet add package`
- Dependencies: Compatible with .NET 8.0

### Implementation
```csharp
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

app.MapMcp(); // Defaults to /sse endpoint
```

### Performance
- Cold start: <1 second (Debug build)
- Endpoint: `/sse` (configurable)
- Tool discovery: Automatic via assembly scanning

## Consequences

### Positive
-  Minimal boilerplate code
-  Automatic JSON Schema generation
-  Built-in parameter validation
-  Official support and documentation

### Negative
-  Preview package (not production-ready designation)
-  Limited community examples
-  API changes possible in future versions

## References

- [MCP C# SDK Documentation](https://github.com/modelcontextprotocol/csharp-sdk)
- [POC Results](../POC-RESULTS.md)
- [SDK Validation](../MCP-SDK-VALIDATION.md)
