using System.Diagnostics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;

namespace StaxMcp.Infrastructure.Observability;

/// <summary>
/// OpenTelemetry configuration for the Stax MCP Server.
/// </summary>
public static class OpenTelemetryConfiguration
{
    public const string ServiceName = "StaxMcpServer";
    public const string ServiceVersion = "1.0.0";

    /// <summary>
    /// Activity source for MCP operations.
    /// </summary>
    public static readonly ActivitySource McpActivitySource = new(ServiceName, ServiceVersion);

    /// <summary>
    /// Configures the resource attributes for OpenTelemetry.
    /// </summary>
    public static ResourceBuilder ConfigureResource()
    {
        return ResourceBuilder.CreateDefault()
            .AddService(
                serviceName: ServiceName,
                serviceVersion: ServiceVersion)
            .AddAttributes(new[]
            {
                new KeyValuePair<string, object>("deployment.environment", 
                    Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production")
            });
    }

    /// <summary>
    /// Configures trace sampling based on environment.
    /// </summary>
    public static double GetTraceSamplingRatio()
    {
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        return environment == "Development" ? 1.0 : 0.1; // 100% in dev, 10% in prod
    }
}
