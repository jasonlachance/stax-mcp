using StaxMcp.Api.HealthChecks;
using StaxMcp.Api.Telemetry;
using StaxMcp.Core.Configuration;
using StaxMcp.Infrastructure.Configuration;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Infrastructure.Observability;
using StaxMcp.Infrastructure.Resilience;
using StaxMcp.Infrastructure.RateLimiting;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;
using Azure.Monitor.OpenTelemetry.Exporter;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using Azure.Identity;
using StackExchange.Redis;
using Microsoft.Azure.StackExchangeRedis;
using Microsoft.ApplicationInsights.AspNetCore.Extensions;
using Microsoft.ApplicationInsights.Extensibility;

var builder = WebApplication.CreateBuilder(args);

// Configure Application Insights (in addition to OpenTelemetry)
var appInsightsConnectionString = builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
if (!string.IsNullOrWhiteSpace(appInsightsConnectionString))
{
    builder.Services.AddApplicationInsightsTelemetry(new ApplicationInsightsServiceOptions
    {
        ConnectionString = appInsightsConnectionString,
        EnableAdaptiveSampling = true,
        EnableQuickPulseMetricStream = true,
        EnableDependencyTrackingTelemetryModule = true,
        EnablePerformanceCounterCollectionModule = true
    });

    builder.Logging.AddApplicationInsights(
        configureTelemetryConfiguration: (config) => config.ConnectionString = appInsightsConnectionString,
        configureApplicationInsightsLoggerOptions: (options) => { }
    );

    // Register custom telemetry initializer
    builder.Services.AddSingleton<ITelemetryInitializer, McpTelemetryInitializer>();

    // Register custom metrics service
    builder.Services.AddSingleton<McpMetrics>();
}

// Configure Application Insights options
builder.Services.Configure<ApplicationInsightsOptions>(builder.Configuration.GetSection(ApplicationInsightsOptions.SectionName));

// Get Application Insights connection string (supports file-based secrets)
var appInsightsOptions = new ApplicationInsightsOptions();
builder.Configuration.GetSection(ApplicationInsightsOptions.SectionName).Bind(appInsightsOptions);
var appInsightsConnection = await appInsightsOptions.GetConnectionStringAsync();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => OpenTelemetryConfiguration.ConfigureResource())
    .WithTracing(tracing =>
    {
        tracing
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddSource(OpenTelemetryConfiguration.ServiceName)
            .SetSampler(new TraceIdRatioBasedSampler(OpenTelemetryConfiguration.GetTraceSamplingRatio()));

        // Add Azure Monitor exporter if connection string is configured
        if (!string.IsNullOrWhiteSpace(appInsightsConnection))
        {
            tracing.AddAzureMonitorTraceExporter(options =>
            {
                options.ConnectionString = appInsightsConnection;
            });
        }
        else
        {
            // Use console exporter for development
            tracing.AddConsoleExporter();
        }
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();

        // Add Azure Monitor exporter if connection string is configured
        if (!string.IsNullOrWhiteSpace(appInsightsConnection))
        {
            metrics.AddAzureMonitorMetricExporter(options =>
            {
                options.ConnectionString = appInsightsConnection;
            });
        }
        else
        {
            // Use console exporter for development
            metrics.AddConsoleExporter();
        }
    });

// Configure memory cache for secret caching
builder.Services.AddMemoryCache(options =>
{
    options.SizeLimit = 100; // Limit cache size
});

// Configure distributed caching (Redis)
var redisConnection = builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    // Register Redis connection FIRST (needed by distributed cache)
    builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
    {
        var logger = sp.GetRequiredService<ILogger<Program>>();
        var configurationOptions = ConfigurationOptions.Parse(redisConnection);

        // Increase timeouts for managed identity token acquisition
        // Azure Entra ID token acquisition can take 5-10 seconds on cold start
        configurationOptions.ConnectTimeout = 15000; // 15 seconds (default is 5 seconds)
        configurationOptions.SyncTimeout = 15000;    // 15 seconds (default is 5 seconds)

        // Configure Azure managed identity authentication for Redis Enterprise and Azure Cache for Redis
        // Check if this is an Azure Redis endpoint (both .redis.azure.net for Enterprise and .redis.cache.windows.net for Azure Cache)
        var endpoint = configurationOptions.EndPoints.FirstOrDefault()?.ToString() ?? "<unknown>";
        var isAzureRedis = endpoint.Contains(".redis.azure.net", StringComparison.OrdinalIgnoreCase) ||
                          endpoint.Contains(".redis.cache.windows.net", StringComparison.OrdinalIgnoreCase);

        if (isAzureRedis)
        {
            try
            {
                // Use Azure Entra ID (formerly Azure AD) authentication with managed identity
                // This requires Microsoft.Azure.StackExchangeRedis package
                var credential = new DefaultAzureCredential();

                // Configure for Entra ID authentication
                configurationOptions.ConfigureForAzureWithTokenCredentialAsync(credential).GetAwaiter().GetResult();

                logger.LogInformation("Configured Azure Managed Identity authentication for Redis at {Endpoint}", endpoint);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to configure managed identity for Redis. Falling back to connection string authentication.");
            }
        }
        else
        {
            logger.LogInformation("Using standard Redis connection (non-Azure endpoint): {Endpoint}", endpoint);
        }

        return ConnectionMultiplexer.Connect(configurationOptions);
    });

    // Configure distributed cache to use the shared connection multiplexer
    // Note: We can't use ConnectionMultiplexerFactory here because it doesn't have access to DI
    // Instead, we'll configure it after building the service provider
    builder.Services.AddSingleton<Microsoft.Extensions.Caching.Distributed.IDistributedCache>(sp =>
    {
        var multiplexer = sp.GetRequiredService<IConnectionMultiplexer>();
        return new Microsoft.Extensions.Caching.StackExchangeRedis.RedisCache(new Microsoft.Extensions.Caching.StackExchangeRedis.RedisCacheOptions
        {
            ConnectionMultiplexerFactory = () => Task.FromResult(multiplexer),
            InstanceName = "StaxMcp:"
        });
    });

    // Configure distributed rate limiting (requires Redis)
    builder.Services.AddDistributedRateLimiting(builder.Configuration);
}
else
{
    // Use in-memory distributed cache for development
    builder.Services.AddDistributedMemoryCache();
}

// Configure Azure Key Vault
var keyVaultUrl = builder.Configuration["KeyVault:Url"];
if (!string.IsNullOrWhiteSpace(keyVaultUrl))
{
    builder.Services.AddSingleton<ISecretProvider>(sp =>
    {
        var cache = sp.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
        var logger = sp.GetRequiredService<ILogger<KeyVaultSecretProvider>>();
        return new KeyVaultSecretProvider(keyVaultUrl, cache, logger);
    });
}

// Configure Stax API options
builder.Services.Configure<StaxApiOptions>(builder.Configuration.GetSection(StaxApiOptions.SectionName));

// Configure Stax API client with HTTP resilience
builder.Services.AddHttpClient<IStaxApiClient, StaxApiClient>()
    .AddStandardResilienceHandler();

// Configure health checks
var healthChecksBuilder = builder.Services.AddHealthChecks();

// Only add Key Vault health check if Key Vault is configured
if (!string.IsNullOrWhiteSpace(keyVaultUrl))
{
    healthChecksBuilder.AddCheck<KeyVaultHealthCheck>("keyvault", tags: new[] { "ready" });
}

// Add Redis health check using the IConnectionMultiplexer singleton
// This ensures the health check uses the same connection with managed identity configured
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    healthChecksBuilder.AddCheck("redis", sp =>
    {
        try
        {
            var connectionMultiplexer = sp.GetRequiredService<IConnectionMultiplexer>();
            // Try to ping Redis to verify connection
            var db = connectionMultiplexer.GetDatabase();
            db.Ping();
            return HealthCheckResult.Healthy("Redis connection is healthy");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis connection failed", ex);
        }
    }, tags: new[] { "ready" }, timeout: TimeSpan.FromSeconds(15));
}

// Configure MCP Server
try
{
    Console.WriteLine("Configuring MCP Server...");
    builder.Services.AddScoped<StaxMcp.Tools.Transactions.GetTransactionTool>();
    builder.Services
        .AddMcpServer()
        .WithHttpTransport()
        .WithToolsFromAssembly(typeof(StaxMcp.Tools.Transactions.GetTransactionTool).Assembly);
    Console.WriteLine("MCP Server configured successfully");
}
catch (Exception ex)
{
    Console.WriteLine($"ERROR configuring MCP Server: {ex.GetType().Name}");
    Console.WriteLine($"Message: {ex.Message}");
    Console.WriteLine($"Stack trace: {ex.StackTrace}");
    if (ex.InnerException != null)
    {
        Console.WriteLine($"Inner exception: {ex.InnerException.GetType().Name}");
        Console.WriteLine($"Inner message: {ex.InnerException.Message}");
    }
    throw;
}

var app = builder.Build();

// Enable developer exception page to see detailed errors
app.UseDeveloperExceptionPage();

// Apply rate limiting middleware (only if Redis is configured)
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    app.UseDistributedRateLimiting();
}

// Add global exception handler
app.Use(async (context, next) =>
{
    try
    {
        Console.WriteLine($"Request: {context.Request.Method} {context.Request.Path}");
        await next();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"\n=== UNHANDLED EXCEPTION ===");
        Console.WriteLine($"Path: {context.Request.Path}");
        Console.WriteLine($"Exception: {ex.GetType().Name}");
        Console.WriteLine($"Message: {ex.Message}");
        Console.WriteLine($"Stack trace:\n{ex.StackTrace}");
        if (ex.InnerException != null)
        {
            Console.WriteLine($"\nInner exception: {ex.InnerException.GetType().Name}");
            Console.WriteLine($"Inner message: {ex.InnerException.Message}");
            Console.WriteLine($"Inner stack trace:\n{ex.InnerException.StackTrace}");
        }
        Console.WriteLine("=== END EXCEPTION ===");
        throw;
    }
});

// Map MCP endpoint
try
{
    Console.WriteLine("Mapping MCP endpoint at /mcp...");
    app.MapMcp("/mcp");
    Console.WriteLine("MCP endpoint mapped successfully");
}
catch (Exception ex)
{
    Console.WriteLine($"ERROR mapping MCP endpoint: {ex.GetType().Name}");
    Console.WriteLine($"Message: {ex.Message}");
    Console.WriteLine($"Stack trace: {ex.StackTrace}");
    throw;
}

// Configure health check endpoints
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false // Basic health check - no dependencies
});

app.MapHealthChecks("/health/startup", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false // Startup check - no dependencies, just confirms app started
});

app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false // Liveness check - no dependencies
});

app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready") // Readiness check - includes dependencies
});

app.Run();
