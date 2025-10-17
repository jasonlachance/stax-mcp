using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.Extensibility;

namespace StaxMcp.Api.Telemetry;

/// <summary>
/// Telemetry initializer to enrich all telemetry with custom MCP properties
/// </summary>
public class McpTelemetryInitializer : ITelemetryInitializer
{
    public void Initialize(ITelemetry telemetry)
    {
        telemetry.Context.Cloud.RoleName = "StaxMcp.Api";
        telemetry.Context.Component.Version = typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown";
    }
}
