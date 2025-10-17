using Microsoft.ApplicationInsights;
using System.Diagnostics.Metrics;

namespace StaxMcp.Api.Telemetry;

/// <summary>
/// Custom metrics for MCP tool usage tracking using OpenTelemetry Metrics API.
/// Metrics are automatically exported to Application Insights via OpenTelemetry.
/// </summary>
public class McpMetrics : IDisposable
{
    private readonly TelemetryClient _telemetryClient;
    private readonly Meter _meter;
    private readonly Counter<long> _toolInvocationsCounter;
    private readonly Histogram<double> _toolExecutionTimeHistogram;
    private readonly Counter<long> _toolErrorsCounter;
    private readonly Counter<long> _cacheHitsCounter;
    private readonly Counter<long> _cacheMissesCounter;
    private readonly Counter<long> _rateLimitHitsCounter;
    private readonly Counter<long> _staxApiCallsCounter;
    private readonly Histogram<double> _staxApiLatencyHistogram;

    public McpMetrics(TelemetryClient telemetryClient)
    {
        _telemetryClient = telemetryClient;
        _meter = new Meter("StaxMcp.Tools", "1.0.0");
        
        _toolInvocationsCounter = _meter.CreateCounter<long>("mcp.tool.invocations", "count", "Total number of MCP tool invocations");
        _toolExecutionTimeHistogram = _meter.CreateHistogram<double>("mcp.tool.execution_time", "ms", "MCP tool execution time in milliseconds");
        _toolErrorsCounter = _meter.CreateCounter<long>("mcp.tool.errors", "count", "Total number of MCP tool errors");
        _cacheHitsCounter = _meter.CreateCounter<long>("mcp.cache.hits", "count", "Total number of cache hits");
        _cacheMissesCounter = _meter.CreateCounter<long>("mcp.cache.misses", "count", "Total number of cache misses");
        _rateLimitHitsCounter = _meter.CreateCounter<long>("mcp.ratelimit.hits", "count", "Total number of rate limit hits");
        _staxApiCallsCounter = _meter.CreateCounter<long>("stax.api.calls", "count", "Total number of Stax API calls");
        _staxApiLatencyHistogram = _meter.CreateHistogram<double>("stax.api.latency", "ms", "Stax API call latency in milliseconds");
    }

    public void TrackToolInvocation(string toolName)
    {
        _toolInvocationsCounter.Add(1, new KeyValuePair<string, object?>("tool.name", toolName));
    }

    public void TrackToolExecution(string toolName, double executionTimeMs, bool success)
    {
        var tags = new[]
        {
            new KeyValuePair<string, object?>("tool.name", toolName),
            new KeyValuePair<string, object?>("success", success.ToString())
        };
        
        _toolExecutionTimeHistogram.Record(executionTimeMs, tags);
        
        if (!success)
        {
            _toolErrorsCounter.Add(1, new KeyValuePair<string, object?>("tool.name", toolName));
        }
    }

    public void TrackCacheHit(string toolName)
    {
        _cacheHitsCounter.Add(1, new KeyValuePair<string, object?>("tool.name", toolName));
    }

    public void TrackCacheMiss(string toolName)
    {
        _cacheMissesCounter.Add(1, new KeyValuePair<string, object?>("tool.name", toolName));
    }

    public void TrackRateLimitHit(string endpoint)
    {
        _rateLimitHitsCounter.Add(1, new KeyValuePair<string, object?>("endpoint", endpoint));
    }

    public void TrackStaxApiCall(string endpoint, DateTimeOffset startTime, double latencyMs, int statusCode)
    {
        var tags = new[]
        {
            new KeyValuePair<string, object?>("endpoint", endpoint),
            new KeyValuePair<string, object?>("status_code", statusCode.ToString())
        };
        
        _staxApiCallsCounter.Add(1, tags);
        _staxApiLatencyHistogram.Record(latencyMs, tags);
        
        // Track dependency in Application Insights for correlation and application map
        _telemetryClient.TrackDependency(
            "Stax API", 
            endpoint, 
            endpoint, 
            null, 
            startTime, 
            TimeSpan.FromMilliseconds(latencyMs), 
            statusCode.ToString(), 
            statusCode >= 200 && statusCode < 300);
    }

    public void Dispose()
    {
        _meter?.Dispose();
    }
}
