# Stax Payments MCP Server - Implementation Plan (C# Read-Only)

**Version**: 1.0
**Last Updated**: October 8, 2025
**Status**: Planning Phase

---

## Table of Contents

- [1. Project Overview](#1-project-overview)
- [2. Core Architecture](#2-core-architecture)
- [3. Security Considerations](#3-security-considerations)
- [4. Read-Only Tools Implementation](#4-read-only-tools-implementation)
- [5. Authentication & Configuration](#5-authentication--configuration)
- [6. Resilience with Polly](#6-resilience-with-polly)
- [7. Caching Strategy](#7-caching-strategy)
- [8. OpenTelemetry Integration](#8-opentelemetry-integration)
- [9. Observability & Monitoring](#9-observability--monitoring)
- [10. Testing Strategy](#10-testing-strategy)
- [11. Containerization](#11-containerization)
- [12. Deployment Options](#12-deployment-options)
- [13. Infrastructure as Code (ARM Templates)](#13-infrastructure-as-code-arm-templates)
- [14. Development Phases](#14-development-phases)
- [15. Success Criteria](#15-success-criteria)
- [16. Risk Management](#16-risk-management)

---

## 1. Project Overview

### 1.1 Objective

Create a **read-only** Model Context Protocol (MCP) server that exposes Stax API query functionality, specifically focusing on:

- **[Transactions API](https://api-docs.staxpayments.com/reference/transactions)**: Retrieving payment/transaction details and history (read-only operations)
- **[Invoices API](https://api-docs.staxpayments.com/reference/invoices)**: Querying invoices and their status
- **[Payment Methods API](https://api-docs.staxpayments.com/reference/payment-methods)**: Retrieving stored payment method details

**Note**: The Stax [Payments API](https://api-docs.staxpayments.com/reference/payments) is for write operations (charging, pre-authorizations, refunds, voids) which are **explicitly excluded** from this read-only MCP server.

### 1.2 Explicitly Excluded (Write Operations)

- ❌ Creating/charging payments
- ❌ Pre-authorizations, captures, refunds, voids
- ❌ Creating, updating, or deleting invoices
- ❌ Sending invoices
- ❌ Any mutating operations

### 1.3 Technology Stack

- **Language**: C# (.NET 8 or later)
- **Framework**: ASP.NET Core Minimal API for MCP HTTP+SSE transport
- **Containerization**: Docker with multi-stage builds and Chiseled Ubuntu base images
- **Deployment**: Azure Container Apps with managed identity and auto-scaling
- **Infrastructure as Code**: ARM templates for Azure, Kubernetes manifests for K8s alternative
- **Local Development**: Docker Compose with Docker secrets (file-based)
- **Resilience**: Polly v8+ for retry policies, circuit breakers, and timeouts
- **Secrets Management**: Azure Key Vault with RBAC, passwordless Redis authentication
- **Caching & Rate Limiting**: Azure Cache for Redis with managed identity (no passwords)
- **Observability**: OpenTelemetry with ASP.NET Core instrumentation
- **HTTP Client**: `HttpClientFactory` with Polly integration
- **Configuration**: `IConfiguration` with environment-specific settings
- **JSON**: System.Text.Json for serialization
- **Validation**: FluentValidation for query parameter validation

---

## 2. Core Architecture

### 2.1 Project Structure

```mermaid
graph TD
    Root["StaxMcp/"]

    Root --> Dockerfile["Dockerfile<br/><i>Multi-stage Docker build</i>"]
    Root --> Dockerignore[".dockerignore<br/><i>Docker build exclusions</i>"]
    Root --> Infrastructure["infrastructure/<br/><i>Deployment Automation</i>"]
    Root --> Src["src/"]

    Infrastructure --> Azure["azure/<br/>ARM templates + deploy scripts"]
    Infrastructure --> Docker["docker/<br/>Docker Compose + secrets"]
    Infrastructure --> K8s["kubernetes/<br/>Manifests + RBAC"]
    Infrastructure --> InfraRead["README.md<br/><i>Complete setup guide</i>"]



    Src --> Api["StaxMcp.Api/<br/><i>MCP Server API Project</i>"]
    Src --> Core["StaxMcp.Core/<br/><i>Core Business Logic</i>"]
    Src --> Infra["StaxMcp.Infrastructure/<br/><i>External Dependencies</i>"]
    Src --> Tools["StaxMcp.Tools/<br/><i>MCP Tool Implementations</i>"]

    Api --> ApiFiles["Program.cs<br/>appsettings.json<br/>StaxMcp.Api.csproj"]

    Core --> CoreMod["Models/"]
    Core --> CoreSvc["Services/<br/>IStaxQueryService.cs<br/>StaxQueryService.cs"]
    Core --> CoreVal["Validation/<br/>QueryValidator.cs"]
    Core --> CoreProj["StaxMcp.Core.csproj"]

    CoreMod --> Pay["Payments/<br/>Transaction.cs<br/>TransactionQuery.cs<br/>PaymentMethod.cs<br/>TransactionSummary.cs"]
    CoreMod --> Inv["Invoices/<br/>Invoice.cs<br/>InvoiceQuery.cs<br/>InvoiceItem.cs<br/>InvoiceStatus.cs"]

    Infra --> InfraClient["Clients/<br/>IStaxApiClient.cs<br/>StaxApiClient.cs<br/>StaxApiOptions.cs"]
    Infra --> InfraKV["KeyVault/<br/>ISecretProvider.cs<br/>AzureKeyVaultProvider.cs"]
    Infra --> InfraRes["Resilience/<br/>PollyPolicies.cs<br/>ResilienceOptions.cs"]
    Infra --> InfraTel["Telemetry/<br/>OpenTelemetryExtensions.cs<br/>ActivitySources.cs"]
    Infra --> InfraProj["StaxMcp.Infrastructure.csproj"]

    Tools --> ToolsPay["Payments/<br/>GetTransactionTool.cs<br/>ListTransactionsTool.cs<br/>GetPaymentMethodTool.cs<br/>ListPaymentMethodsTool.cs"]
    Tools --> ToolsInv["Invoices/<br/>GetInvoiceTool.cs<br/>ListInvoicesTool.cs
│       │   └── GetInvoiceStatusTool.cs
│       ├── Reports/
│       │   ├── GetPaymentSummaryTool.cs  # Aggregated payment data
│       │   └── GetInvoiceSummaryTool.cs  # Aggregated invoice data
│       ├── Abstractions/
│       │   ├── IStaxTool.cs             # Base interface for tools
│       │   └── StaxToolBase.cs          # Base class with common logic
│       └── StaxMcp.Tools.csproj
│
├── tests/
│   ├── StaxMcp.Tests.Unit/
│   └── StaxMcp.Tests.Integration/
│
├── docs/
│   ├── README.md
│   ├── CONFIGURATION.md
│   └── API_REFERENCE.md
│
├── StaxMcp.sln
└── Directory.Build.props
```

### 2.2 NuGet Package Dependencies

**StaxMcp.Api:**

- `Microsoft.AspNetCore.OpenApi`
- `OpenTelemetry.Exporter.Console`
- `OpenTelemetry.Exporter.OpenTelemetryProtocol`
- `OpenTelemetry.Extensions.Hosting`
- `OpenTelemetry.Instrumentation.AspNetCore`
- `OpenTelemetry.Instrumentation.Http`

**StaxMcp.Infrastructure:**

- `Azure.Identity` (>= 1.10.0)
- `Azure.Security.KeyVault.Secrets` (>= 4.5.0)
- `Microsoft.Extensions.Http.Resilience` (>= 8.0.0) - Replaces Microsoft.Extensions.Http.Polly
- `Polly.Core` (>= 8.0.0)
- `Polly.Extensions` (>= 8.0.0)
- `Microsoft.Extensions.Caching.StackExchangeRedis` (>= 8.0.0) - For distributed caching
- `OpenTelemetry.Api` (>= 1.7.0)
- `OpenTelemetry.Instrumentation.Http` (>= 1.7.0)
- `OpenTelemetry.Instrumentation.StackExchangeRedis` (>= 1.0.0-rc9.14) - For Redis telemetry

**StaxMcp.Core:**

- `FluentValidation`
- `System.Text.Json`

**StaxMcp.Tests:**

- `xUnit`
- `Moq` or `NSubstitute`
- `FluentAssertions`
- `Microsoft.AspNetCore.Mvc.Testing`
- `WireMock.Net`

---

## 5. Authentication & Configuration

### 5.1 Azure Key Vault Integration

**Purpose**: Securely store and retrieve Stax API keys without hardcoding credentials.

**Configuration (`appsettings.json`):**

```json
{
  "AzureKeyVault": {
    "VaultUri": "https://your-keyvault.vault.azure.net/",
    "SecretNames": {
      "StaxReadOnlyApiKey": "stax-readonly-api-key"
    }
  },
  "Stax": {
    "BaseUrl": "https://apiprod.fattlabs.com",
    "UseSandbox": false,
    "RateLimitPerMinute": 100
  }
}
```

**Implementation Pattern:**

```csharp
public interface ISecretProvider
{
    Task<string> GetSecretAsync(string secretName, CancellationToken cancellationToken = default);
}

public class AzureKeyVaultProvider : ISecretProvider
{
    private readonly SecretClient _secretClient;
    private readonly IMemoryCache _secretCache;
    private readonly ILogger<AzureKeyVaultProvider> _logger;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);

    public AzureKeyVaultProvider(
        IConfiguration configuration,
        IMemoryCache memoryCache,
        ILogger<AzureKeyVaultProvider> logger)
    {
        var vaultUri = configuration["AzureKeyVault:VaultUri"];
        var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            Retry = { MaxRetries = 3, Delay = TimeSpan.FromSeconds(1) }
        });

        _secretClient = new SecretClient(new Uri(vaultUri), credential);
        _secretCache = memoryCache;
        _logger = logger;
    }

    public async Task<string> GetSecretAsync(string secretName, CancellationToken cancellationToken)
    {
        return await _secretCache.GetOrCreateAsync(
            $"keyvault:{secretName}",
            async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;

                try
                {
                    var secret = await _secretClient.GetSecretAsync(
                        secretName,
                        cancellationToken: cancellationToken);

                    _logger.LogInformation(
                        "Retrieved secret {SecretName} from Key Vault",
                        secretName);

                    return secret.Value.Value;
                }
                catch (RequestFailedException ex) when (ex.Status == 404)
                {
                    _logger.LogError(
                        "Secret {SecretName} not found in Key Vault",
                        secretName);
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Error retrieving secret {SecretName} from Key Vault",
                        secretName);
                    throw;
                }
            });
    }
}
```

**Authentication Methods by Environment:**

**Managed Identity First Principle**: Always use Managed Identity for Azure service authentication. Service principals should only be used for CI/CD pipelines, never for application runtime authentication.

- **Local Development**: Azure CLI (via DefaultAzureCredential) or Visual Studio authentication
- **Azure Container Apps**: System-assigned Managed Identity (recommended)
- **Azure App Service**: System-assigned Managed Identity
- **Azure Kubernetes Service**: Workload Identity (federated credentials)
- **CI/CD Pipelines**: Service principals with least privilege (deployment only, not runtime)

**DefaultAzureCredential Chain**:

1. **ManagedIdentityCredential** - Used in Azure (Container Apps, App Service, AKS)
2. **AzureCliCredential** - Used in local development
3. **VisualStudioCredential** - Used when debugging in Visual Studio
4. Falls back through chain until valid credential found

**Why Managed Identity?**

- ✅ Zero credentials in code or configuration
- ✅ Automatic credential rotation by Azure
- ✅ No secret management overhead
- ✅ Audit trail in Azure AD
- ✅ Least privilege access via RBAC

---

## 6. Resilience with Polly

### 6.1 Resilience Policies for Read-Only Operations

**Configuration Model:**

```csharp
public class ResilienceOptions
{
    public RetryOptions Retry { get; set; } = new();
    public CircuitBreakerOptions CircuitBreaker { get; set; } = new();
    public TimeoutOptions Timeout { get; set; } = new();
}

public class RetryOptions
{
    public int MaxRetryAttempts { get; set; } = 3;
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(1);
    public double BackoffMultiplier { get; set; } = 2.0;
}

public class CircuitBreakerOptions
{
    public int FailureThreshold { get; set; } = 5;
    public TimeSpan BreakDuration { get; set; } = TimeSpan.FromSeconds(30);
    public int MinimumThroughput { get; set; } = 10;
}

public class TimeoutOptions
{
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
```

**Policy Pipeline:**

1. **Timeout Policy**: Prevents hanging requests (30s default)
2. **Retry Policy**: Exponential backoff for transient failures
3. **Circuit Breaker**: Fails fast during sustained outages

**HttpClient Registration (Polly v8+):**

```csharp
builder.Services.AddHttpClient<IStaxApiClient, StaxApiClient>()
    .AddResilienceHandler("stax-api-resilience", (builder, context) =>
    {
        var options = context.ServiceProvider
            .GetRequiredService<IOptions<ResilienceOptions>>().Value;
        var logger = context.ServiceProvider
            .GetRequiredService<ILogger<StaxApiClient>>();

        // Polly v8 resilience pipeline
        builder
            .AddTimeout(TimeSpan.FromSeconds(30))
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = options.Retry.MaxRetryAttempts,
                Delay = options.Retry.InitialDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .HandleResult(response =>
                        response.StatusCode == HttpStatusCode.TooManyRequests ||
                        response.StatusCode >= HttpStatusCode.InternalServerError),
                OnRetry = args =>
                {
                    logger.LogWarning(
                        "Retry attempt {AttemptNumber} after {Delay}ms for {Url}",
                        args.AttemptNumber,
                        args.RetryDelay.TotalMilliseconds,
                        args.Outcome.Result?.RequestMessage?.RequestUri);
                    return ValueTask.CompletedTask;
                }
            })
            .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = options.CircuitBreaker.FailureThreshold,
                SamplingDuration = TimeSpan.FromSeconds(30),
                MinimumThroughput = 10,
                BreakDuration = options.CircuitBreaker.BreakDuration,
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .HandleResult(response =>
                        response.StatusCode >= HttpStatusCode.InternalServerError),
                OnOpened = args =>
                {
                    logger.LogError(
                        "Circuit breaker opened due to {FailureRate}% failure rate",
                        args.BreakDuration.TotalSeconds);
                    return ValueTask.CompletedTask;
                }
            });
    });
```

### 6.2 CORS Configuration

**Purpose**: Allow MCP clients from different origins to access the API.

**Configuration (`appsettings.json`):**

```json
{
  "Cors": {
    "AllowedOrigins": ["http://localhost:3000", "https://app.example.com"],
    "AllowCredentials": true,
    "MaxAge": 3600
  }
}
```

**Implementation:**

```csharp
public static class CorsConfiguration
{
    public static IServiceCollection AddStaxMcpCors(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        var allowCredentials = configuration.GetValue<bool>("Cors:AllowCredentials");
        var maxAge = configuration.GetValue<int>("Cors:MaxAge", 3600);

        services.AddCors(options =>
        {
            options.AddPolicy("StaxMcpPolicy", builder =>
            {
                builder
                    .WithOrigins(allowedOrigins)
                    .AllowAnyMethod()
                    .AllowAnyHeader();

                if (allowCredentials)
                {
                    builder.AllowCredentials();
                }

                builder.SetPreflightMaxAge(TimeSpan.FromSeconds(maxAge));
            });
        });

        return services;
    }
}

// In Program.cs:
builder.Services.AddStaxMcpCors(builder.Configuration);

var app = builder.Build();
app.UseCors("StaxMcpPolicy");
```

**Security Notes:**

- ✅ Use specific origins (avoid wildcard `*` in production)
- ✅ Only enable credentials if required by authentication mechanism
- ✅ Set reasonable preflight cache duration (1 hour default)
- ✅ Review CORS policy before production deployment

### 6.3 Rate Limiting

**Strategy**: 90 requests/minute (90% of Stax's 100 req/min limit)

**⚠️ Critical Design Consideration**: With auto-scaling (1-10 replicas), in-memory rate limiting is **not sufficient**.

**✅ Decision (ADR-001 - Accepted)**: Redis-Based Distributed Rate Limiting

#### Implementation: Distributed Rate Limiting with Redis

```csharp
// NuGet: RedisRateLimiting or AspNetCoreRateLimit
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
});

builder.Services.AddDistributedRateLimiter(options =>
{
    options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
        PartitionedRateLimiter.Create<HttpContext, string>(
            context => RateLimitPartition.GetSlidingWindowLimiter(
                partitionKey: "stax-api-global",
                factory: partition => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = 90,
                    Window = TimeSpan.FromMinutes(1),
                    SegmentsPerWindow = 6
                })));
});
```

#### Option 2: Ingress-Level Rate Limiting (Azure Front Door/APIM)

- Configure rate limiting at Azure Front Door or API Management
- Centralized enforcement before requests reach container replicas
- No application-level rate limiting needed
- Higher cost but simpler application architecture

#### Option 3: Per-Replica Limits (Development/Single-Replica Only)

```csharp
// ⚠️ WARNING: Only works correctly with 1 replica!
// With N replicas, effective limit becomes N * 90 requests/minute
builder.Services.AddRateLimiter(options =>
{
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
        context => RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: "stax-api",
            factory: partition => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 90 / maxReplicas, // Must divide by max replicas
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6
            }));
});
```

**Configuration Details (ADR-001)**:

- **Azure Cache for Redis**: Basic C0 (250MB, 256 connections)
- **Cost**: $15/month (shared with distributed caching - see ADR-004)
- **Connection Pooling**: Min 5, Max 50 connections
- **Window**: 90 requests per minute, sliding window with 6 segments (10-second windows)
- **Failover**: Circuit breaker pattern with fail-open strategy during Redis outage

---

## 8. OpenTelemetry Integration

### 8.1 Instrumentation Setup

**Activity Sources:**

```csharp
public static class ActivitySources
{
    private static readonly string Version =
        typeof(ActivitySources).Assembly
            .GetName()
            .Version?
            .ToString() ?? "1.0.0";

    public static readonly ActivitySource Api = new("StaxMcp.Api", Version);
    public static readonly ActivitySource Core = new("StaxMcp.Core", Version);
    public static readonly ActivitySource Infrastructure = new("StaxMcp.Infrastructure", Version);
    public static readonly ActivitySource Tools = new("StaxMcp.Tools", Version);
}
```

**OpenTelemetry Configuration:**

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing
            .AddSource(ActivitySources.Api.Name)
            .AddSource(ActivitySources.Core.Name)
            .AddSource(ActivitySources.Infrastructure.Name)
            .AddSource(ActivitySources.Tools.Name)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddOtlpExporter();
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation()
            .AddMeter("StaxMcp.Payments")
            .AddMeter("StaxMcp.Invoices")
            .AddOtlpExporter();
    });
```

### 8.2 Custom Instrumentation Example

```csharp
public async Task<Transaction> GetTransactionAsync(string id, CancellationToken ct)
{
    using var activity = ActivitySources.Core.StartActivity("GetTransaction");
    activity?.SetTag("transaction.id", id);

    try
    {
        var transaction = await _apiClient.GetAsync<Transaction>($"/transaction/{id}", ct);
        activity?.SetTag("transaction.status", transaction.Status);
        activity?.SetTag("transaction.type", transaction.Type);
        activity?.SetTag("transaction.amount", transaction.Total);
        activity?.SetTag("environment", Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"));
        activity?.SetStatus(ActivityStatusCode.Ok);
        return transaction;
    }
    catch (Exception ex)
    {
        activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
        activity?.SetTag("error.type", ex.GetType().Name);
        activity?.SetTag("error.message", ex.Message);
        activity?.RecordException(ex);
        throw;
    }
}
```

**Cancellation Token Propagation Best Practices:**

```csharp
// ✅ GOOD: Propagate cancellation tokens through entire call chain
public async Task<IEnumerable<Transaction>> ListTransactionsAsync(
    TransactionQuery query,
    CancellationToken cancellationToken)
{
    // Validate with cancellation support
    await _validator.ValidateAndThrowAsync(query, cancellationToken);

    // Check cache with cancellation
    var cacheKey = CacheKeyBuilder.BuildTransactionListKey(query);
    var cached = await _cache.GetOrCreateAsync(
        cacheKey,
        async () => await FetchFromApiAsync(query, cancellationToken),
        TimeSpan.FromMinutes(5));

    return cached;
}

private async Task<IEnumerable<Transaction>> FetchFromApiAsync(
    TransactionQuery query,
    CancellationToken cancellationToken)
{
    // API client call with cancellation
    return await _apiClient.GetAsync<IEnumerable<Transaction>>(
        "/transactions",
        queryParams: query,
        cancellationToken);
}

// ❌ BAD: Not propagating cancellation token
public async Task<Transaction> GetTransactionBadAsync(string id)
{
    // Missing CancellationToken parameter entirely
    return await _apiClient.GetAsync<Transaction>($"/transaction/{id}", CancellationToken.None);
}
```

---

## 4. Read-Only Tools Implementation

### 4.1 Available MCP Tools (9 Total)

**Payment/Transaction Tools:**

1. **get_transaction** - Retrieve transaction details by ID
2. **list_transactions** - Query transactions with filters (date, status, customer, amount)
3. **get_payment_method** - Get payment method details
4. **list_payment_methods** - List customer's stored payment methods

**Invoice Tools:**
5. **get_invoice** - Retrieve invoice details by ID
6. **list_invoices** - Query invoices with filters (status, customer, dates, overdue)
7. **get_invoice_status** - Quick status check (lightweight)

**Reporting Tools:**
8. **get_payment_summary** - Aggregated payment statistics and trends
9. **get_invoice_summary** - Invoice aging report and AR metrics

### 4.2 Data Models

**Transaction Model:**

```csharp
using System.ComponentModel.DataAnnotations;

public record Transaction
{
    [Required]
    public string Id { get; init; } = string.Empty;

    [Required]
    public string PaymentMethodId { get; init; } = string.Empty;

    [Range(0, int.MaxValue)]
    public int Total { get; init; }

    [Required]
    public string Status { get; init; } = string.Empty;

    [Required]
    public string Type { get; init; } = string.Empty;

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }

    public bool IsVoided { get; init; }

    public bool IsRefunded { get; init; }

    public bool IsRefundable { get; init; }

    // Customer and invoice relationships critical for migration
    public string? CustomerId { get; init; }

    public string? InvoiceId { get; init; }

    public string? ParentId { get; init; } // For refunds/voids tracking

    // Additional transaction details
    public string Method { get; init; } = "card"; // card, bank, etc.

    public string? Reference { get; init; } // External reference number

    public int AuthorizedAmount { get; init; }

    public DateTime? BatchedAt { get; init; }

    // Card details (if applicable)
    public string? LastFour { get; init; }

    public string? CardBrand { get; init; }

    // Metadata for custom fields and QuickBooks integration
    public Dictionary<string, object> Meta { get; init; } = new();

    // Nested customer data for efficiency
    public TransactionCustomer? Customer { get; init; }
}

public record TransactionCustomer
{
    public string Id { get; init; } = string.Empty;
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? Email { get; init; }
    public string? Company { get; init; }
}
```

**Invoice Model:**

```csharp
using System.ComponentModel.DataAnnotations;

public record Invoice
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Id { get; init; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string CustomerId { get; init; } = string.Empty;

    [Required]
    [MinLength(1, ErrorMessage = "Invoice must have at least one item")]
    public List<InvoiceItem> Items { get; init; } = new();

    [Range(0, int.MaxValue)]
    public int Total { get; init; }

    [Range(0, int.MaxValue)]
    public int Subtotal { get; init; }

    [Range(0, int.MaxValue)]
    public int Tax { get; init; }

    [Range(0, int.MaxValue)]
    public int Discount { get; init; }

    [Required]
    public InvoiceStatus Status { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }

    public DateTime? DueDate { get; init; }

    // Invoice lifecycle timestamps critical for migration
    public DateTime? SentAt { get; init; }

    public DateTime? ViewedAt { get; init; }

    public DateTime? PaidAt { get; init; }

    public DateTime? DeletedAt { get; init; }

    // Additional invoice details
    public string? Memo { get; init; }

    public string? Url { get; init; } // Hosted invoice URL

    // Metadata for custom fields and QuickBooks integration
    public Dictionary<string, object> Meta { get; init; } = new();

    // Payment tracking for migration reconciliation
    public List<string> PaymentIds { get; init; } = new();

    // Nested customer data for efficiency
    public InvoiceCustomer? Customer { get; init; }
}

public record InvoiceCustomer
{
    public string Id { get; init; } = string.Empty;
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? Email { get; init; }
    public string? Company { get; init; }
    public string? Phone { get; init; }
}

public record InvoiceItem
{
    public string? Id { get; init; }

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Description { get; init; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int Quantity { get; init; }

    [Range(0, int.MaxValue)]
    public int UnitPrice { get; init; }

    [Range(0, int.MaxValue)]
    public int Total { get; init; }

    // Catalog integration for migration
    public string? ItemId { get; init; }

    public DateTime? CreatedAt { get; init; }

    public DateTime? UpdatedAt { get; init; }

    // Metadata for custom fields
    public Dictionary<string, object> Meta { get; init; } = new();
}

public enum InvoiceStatus
{
    // Status values as defined in Stax API documentation
    // https://api-docs.staxpayments.com/reference/invoices
    DRAFT,              // Created but not sent/viewed
    SENT,               // Sent via email (sent_at timestamp recorded)
    VIEWED,             // Customer has viewed the invoice (viewed_at timestamp)
    PAID,               // Fully paid (paid_at timestamp recorded)
    PARTIALLY_APPLIED,  // Payment made for less than total amount (was successful)
    ATTEMPTED,          // Payment attempt was made but failed
    DELETED             // Soft-deleted (deleted_at timestamp recorded)
}

**Payment Method Model:**

```csharp
using System.ComponentModel.DataAnnotations;

public record PaymentMethod
{
    [Required]
    public string Id { get; init; } = string.Empty;

    [Required]
    public string CustomerId { get; init; } = string.Empty;

    [Required]
    public string Method { get; init; } = string.Empty;

    public string? PersonName { get; init; }

    public string? CardType { get; init; }

    public string? CardLastFour { get; init; }

    public string? CardExp { get; init; }

    public string? BankName { get; init; }

    public string? BankType { get; init; }

    public string? BankHolderType { get; init; }

    public string? BankLastFour { get; init; }

    public string? BinType { get; init; }

    [Required]
    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }

    public DateTime? DeletedAt { get; init; }

    public bool IsDefault { get; init; }

    public string Nickname { get; init; } = string.Empty;

    public Dictionary<string, object> Meta { get; init; } = new();

    public PaymentMethodCustomer? Customer { get; init; }
}

public record PaymentMethodCustomer
{
    public string Id { get; init; } = string.Empty;
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? Email { get; init; }
    public string? Company { get; init; }
}
```

---

## 7. Caching Strategy

**✅ Decision (ADR-004 - Accepted)**: Distributed Cache with Redis

### 7.1 Response Caching Configuration

**Purpose**: Reduce API calls and improve performance for frequently accessed data.

**Redis Configuration (Shared with Rate Limiting)**:

- **Azure Cache for Redis**: Basic C0 (250MB, 256 connections)
- **Cost**: $0 additional (shared with ADR-001 rate limiting, total $15/month)
- **Target Cache Hit Rate**: 60%+
- **Expected API Call Reduction**: 50%+

**Cache Expiration Strategy:**

```json
{
  "Cache": {
    "EnableCaching": true,
    "DefaultExpiration": "00:05:00",
    "EndpointExpirations": {
      "/transaction/{id}": "00:10:00",
      "/invoice/{id}": "00:05:00",
      "/payment-methods": "00:15:00",
      "/transactions": "00:02:00",
      "/invoices": "00:02:00"
    }
  }
}
```

**Implementation:**

```csharp
public interface IResponseCache
{
    Task<T?> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? expiration = null);
}

// ⚠️ WARNING: Use DistributedResponseCache for multi-replica deployments!
// This in-memory implementation only works correctly with single replica (max-replicas=1)
public class MemoryResponseCache : IResponseCache
{
    private readonly IMemoryCache _cache;

    public async Task<T?> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? expiration)
    {
        return await _cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = expiration ?? TimeSpan.FromMinutes(5);
            return await factory();
        });
    }
}

// Distributed cache implementation for multi-replica scenarios (requires Redis)
public class DistributedResponseCache : IResponseCache
{
    private readonly IDistributedCache _cache;
    private readonly ILogger<DistributedResponseCache> _logger;

    public DistributedResponseCache(
        IDistributedCache cache,
        ILogger<DistributedResponseCache> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    // Redis configuration in Program.cs:
    // builder.Services.AddStackExchangeRedisCache(options =>
    // {
    //     options.Configuration = builder.Configuration.GetConnectionString("Redis");
    //     options.InstanceName = "StaxMcp:";
    //     options.ConfigurationOptions = new ConfigurationOptions
    //     {
    //         AbortOnConnectFail = false,
    //         ConnectTimeout = 5000,
    //         SyncTimeout = 5000,
    //         EndPoints = { builder.Configuration["Redis:Endpoint"] },
    //         Password = builder.Configuration["Redis:AccessKey"],
    //         Ssl = true
    //     };
    // });

    public async Task<T?> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan? expiration)
    {
        var cachedBytes = await _cache.GetAsync(key);

        if (cachedBytes != null)
        {
            var cachedJson = System.Text.Encoding.UTF8.GetString(cachedBytes);
            return System.Text.Json.JsonSerializer.Deserialize<T>(cachedJson);
        }

        var value = await factory();

        if (value != null)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(value);
            var bytes = System.Text.Encoding.UTF8.GetBytes(json);

            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiration ?? TimeSpan.FromMinutes(5)
            };

            await _cache.SetAsync(key, bytes, options);
        }

        return value;
    }
}
```

### 7.2 Cache Key Generation

```csharp
public static class CacheKeyBuilder
{
    public static string BuildTransactionKey(string id) => $"transaction:{id}";

    public static string BuildTransactionListKey(TransactionQuery query)
        => $"transactions:{ComputeHash(query)}";

    private static string ComputeHash(object obj)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(obj);
        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
```

---

## 11. Containerization

### 11.1 Multi-Stage Dockerfile

**Purpose**: Create optimized, production-ready container images with minimal attack surface.

**Dockerfile:**

```dockerfile
# Stage 1: Build
# Pin to specific .NET SDK version for reproducible builds
FROM mcr.microsoft.com/dotnet/sdk:8.0.10 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Copy project files and restore dependencies
COPY ["src/StaxMcp.Api/StaxMcp.Api.csproj", "StaxMcp.Api/"]
COPY ["src/StaxMcp.Core/StaxMcp.Core.csproj", "StaxMcp.Core/"]
COPY ["src/StaxMcp.Infrastructure/StaxMcp.Infrastructure.csproj", "StaxMcp.Infrastructure/"]
COPY ["src/StaxMcp.Tools/StaxMcp.Tools.csproj", "StaxMcp.Tools/"]
RUN dotnet restore "StaxMcp.Api/StaxMcp.Api.csproj"

# Copy source code and build
COPY src/ .
WORKDIR "/src/StaxMcp.Api"
RUN dotnet build "StaxMcp.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build

# Stage 2: Publish
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "StaxMcp.Api.csproj" \
    -c $BUILD_CONFIGURATION \
    -o /app/publish \
    /p:UseAppHost=false

# Stage 3: Runtime
# Pin to specific .NET runtime version for security and stability
FROM mcr.microsoft.com/dotnet/aspnet:8.0.10 AS final
WORKDIR /app

# Create non-root user for security
RUN groupadd -r appuser && useradd -r -g appuser appuser

# Copy published application
COPY --from=publish /app/publish .

# Switch to non-root user
USER appuser

# Configure ASP.NET Core
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

# Health check strategy (ADR-005 - Accepted)
# ✅ Decision: Native Container Apps Health Probes (Option 2)
# No HEALTHCHECK directive in Dockerfile - configure health probes in Container Apps configuration
# Benefits: Zero dependencies, smaller image size (~8MB saved), reduced attack surface
# Health endpoints: /health/live (liveness), /health/ready (readiness with Key Vault + Redis checks)

# Start application
ENTRYPOINT ["dotnet", "StaxMcp.Api.dll"]
```

### 11.2 .dockerignore

```text
**/.git
**/.gitignore
**/.vs
**/.vscode
**/bin
**/obj
**/*.md
**/secrets.json
**/appsettings.Development.json
**/Dockerfile*
**/.dockerignore
```

### 11.3 Container Security Best Practices

- ✅ **Non-root user**: Run as `appuser` (not root)
- ✅ **Minimal base image**: Use `aspnet:8.0` runtime (not SDK)
- ✅ **Multi-stage build**: Separate build and runtime stages
- ✅ **No secrets in image**: Use environment variables and Key Vault
- ✅ **Health checks**: Enable container orchestrator health monitoring
- ✅ **Vulnerability scanning**: Scan images in CI/CD pipeline
- ✅ **Image signing**: Sign images for supply chain security

### 11.4 Local Docker Development

**Build and run locally:**

```bash
# Build image
docker build -t stax-mcp:dev .

# Run with Azure CLI authentication (recommended for local development)
# DefaultAzureCredential will automatically use your Azure CLI login
az login

docker run -p 8080:8080 \
  -e AzureKeyVault__VaultUri="https://stax-mcp-kv.vault.azure.net/" \
  -v $HOME/.azure:/root/.azure:ro \
  stax-mcp:dev

# Test endpoint
curl http://localhost:8080/health
```

**Note**: This approach uses Azure CLI authentication via volume mount, eliminating the need for service principal credentials. DefaultAzureCredential will use your Azure CLI session automatically.

**Docker Compose (optional for local development):**

```yaml
version: '3.8'
services:
  stax-mcp:
    build: .
    ports:
      - "8080:8080"
    environment:
      - AzureKeyVault__VaultUri=https://stax-mcp-kv.vault.azure.net/
      - ASPNETCORE_ENVIRONMENT=Development
    env_file:
      - .env.local  # Contains AZURE_* credentials
```

### 8.5 Complete Program.cs Configuration

**Full Dependency Injection and Middleware Setup:**

```csharp
using StaxMcp.Infrastructure.KeyVault;
using StaxMcp.Infrastructure.Resilience;
using StaxMcp.Infrastructure.Telemetry;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Core.Services;
using ModelContextProtocol.Server;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// 1. Configuration
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true)
    .AddEnvironmentVariables();

// 2. CORS Configuration
builder.Services.AddStaxMcpCors(builder.Configuration);

// 3. Caching Strategy (based on Phase 0 ADR)
if (builder.Configuration.GetValue<bool>("Cache:UseDistributed"))
{
    // Distributed cache for multi-replica deployments
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = builder.Configuration.GetConnectionString("Redis");
        options.InstanceName = "StaxMcp:";
    });
    builder.Services.AddSingleton<IResponseCache, DistributedResponseCache>();
}
else
{
    // In-memory cache (development/single-replica only)
    builder.Services.AddMemoryCache();
    builder.Services.AddSingleton<IResponseCache, MemoryResponseCache>();
}

// 4. Key Vault Integration
builder.Services.AddSingleton<ISecretProvider, AzureKeyVaultProvider>();

// 5. Resilience Options
builder.Services.Configure<ResilienceOptions>(builder.Configuration.GetSection("Resilience"));

// 6. OpenTelemetry
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(
        serviceName: "StaxMcp.Api",
        serviceVersion: typeof(Program).Assembly.GetName().Version?.ToString()))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSource(ActivitySources.Api.Name)
        .AddSource(ActivitySources.Core.Name)
        .AddSource(ActivitySources.Infrastructure.Name)
        .AddSource(ActivitySources.Tools.Name)
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddOtlpExporter());

// 7. HTTP Client with Polly Resilience
builder.Services.AddHttpClient<IStaxApiClient, StaxApiClient>()
    .AddResilienceHandler("stax-api-resilience", (resilienceBuilder, context) =>
    {
        var options = context.ServiceProvider.GetRequiredService<IOptions<ResilienceOptions>>().Value;
        var logger = context.ServiceProvider.GetRequiredService<ILogger<StaxApiClient>>();

        resilienceBuilder
            .AddTimeout(options.Timeout.RequestTimeout)
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = options.Retry.MaxRetryAttempts,
                Delay = options.Retry.InitialDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true
            })
            .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = options.CircuitBreaker.FailureThreshold / 100.0,
                BreakDuration = options.CircuitBreaker.BreakDuration
            });
    });

// 8. Rate Limiting (based on Phase 0 ADR)
if (builder.Configuration.GetValue<bool>("RateLimiting:UseDistributed"))
{
    // Redis-based distributed rate limiting (multi-replica)
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = builder.Configuration.GetConnectionString("Redis");
    });
    builder.Services.AddDistributedRateLimiter();
}
else
{
    // In-memory rate limiting (development/single-replica only)
    builder.Services.AddRateLimiter(options =>
    {
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
            context => RateLimitPartition.GetSlidingWindowLimiter(
                "global",
                _ => new SlidingWindowRateLimiterOptions
                {
                    Window = TimeSpan.FromMinutes(1),
                    PermitLimit = 90,
                    QueueLimit = 10,
                    SegmentsPerWindow = 6
                }));
    });
}

// 9. Business Services
builder.Services.AddScoped<IStaxQueryService, StaxQueryService>();

// 10. MCP Server with HTTP SSE Transport
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

// 11. Health Checks
builder.Services.AddHealthChecks()
    .AddCheck<KeyVaultHealthCheck>("keyvault", tags: new[] { "ready" })
    .AddRedis(
        builder.Configuration.GetConnectionString("Redis") ?? "",
        name: "redis",
        tags: new[] { "ready", "cache" });

// 12. Build Application
var app = builder.Build();

// 12. Middleware Pipeline
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseHttpsRedirection();
app.UseCors("StaxMcpPolicy");
app.UseRateLimiter();

// 13. Health Check Endpoints
app.MapHealthChecks("/health");
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false // Always healthy for liveness
});

// 14. MCP Endpoints
app.MapMcp();

// 15. Warmup: Pre-fetch secrets during startup
using (var scope = app.Services.CreateScope())
{
    var secretProvider = scope.ServiceProvider.GetRequiredService<ISecretProvider>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        logger.LogInformation("Pre-fetching API key from Key Vault...");
        await secretProvider.GetSecretAsync(
            app.Configuration["AzureKeyVault:SecretNames:StaxReadOnlyApiKey"] ?? "stax-readonly-api-key",
            CancellationToken.None);
        logger.LogInformation("API key successfully cached");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Failed to pre-fetch API key. Application may experience slow first request.");
    }
}

app.Run();
```

### 11.6 Complete Program.cs Example

**Full Dependency Injection and Middleware Configuration:**

```csharp
using StaxMcp.Infrastructure.KeyVault;
using StaxMcp.Infrastructure.Resilience;
using StaxMcp.Infrastructure.Telemetry;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Core.Services;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// 1. Configuration
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true)
    .AddEnvironmentVariables();

// 2. CORS Configuration
builder.Services.AddStaxMcpCors(builder.Configuration);

// 3. Caching Strategy (based on Phase 0 ADR)
if (builder.Configuration.GetValue<bool>("Cache:UseDistributed"))
{
    // Distributed cache for multi-replica deployments
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = builder.Configuration.GetConnectionString("Redis");
        options.InstanceName = "StaxMcp:";
    });
    builder.Services.AddSingleton<IResponseCache, DistributedResponseCache>();
}
else
{
    // In-memory cache (development/single-replica only)
    builder.Services.AddMemoryCache();
    builder.Services.AddSingleton<IResponseCache, MemoryResponseCache>();
}

// 4. Key Vault Integration
builder.Services.AddSingleton<ISecretProvider, AzureKeyVaultProvider>();

// 5. Resilience Options
builder.Services.Configure<ResilienceOptions>(builder.Configuration.GetSection("Resilience"));

// 6. OpenTelemetry
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(
        serviceName: "StaxMcp.Api",
        serviceVersion: typeof(Program).Assembly.GetName().Version?.ToString()))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSource(ActivitySources.Api.Name)
        .AddSource(ActivitySources.Core.Name)
        .AddSource(ActivitySources.Infrastructure.Name)
        .AddSource(ActivitySources.Tools.Name)
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddOtlpExporter());

// 7. HTTP Client with Polly Resilience
builder.Services.AddHttpClient<IStaxApiClient, StaxApiClient>()
    .AddResilienceHandler("stax-api-resilience", (resilienceBuilder, context) =>
    {
        var options = context.ServiceProvider.GetRequiredService<IOptions<ResilienceOptions>>().Value;
        var logger = context.ServiceProvider.GetRequiredService<ILogger<StaxApiClient>>();

        resilienceBuilder
            .AddTimeout(options.Timeout.RequestTimeout)
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = options.Retry.MaxRetryAttempts,
                Delay = options.Retry.InitialDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true
            })
            .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = options.CircuitBreaker.FailureThreshold / 100.0,
                BreakDuration = options.CircuitBreaker.BreakDuration
            });
    });

// 8. Rate Limiting (based on Phase 0 ADR)
if (builder.Configuration.GetValue<bool>("RateLimiting:UseDistributed"))
{
    // Redis-based distributed rate limiting (multi-replica)
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = builder.Configuration.GetConnectionString("Redis");
    });
    builder.Services.AddDistributedRateLimiter();
}
else
{
    // In-memory rate limiting (development/single-replica only)
    builder.Services.AddRateLimiter(options =>
    {
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
            context => RateLimitPartition.GetSlidingWindowLimiter(
                "global",
                _ => new SlidingWindowRateLimiterOptions
                {
                    Window = TimeSpan.FromMinutes(1),
                    PermitLimit = 90,
                    QueueLimit = 10,
                    SegmentsPerWindow = 6
                }));
    });
}

// 9. Business Services
builder.Services.AddScoped<IStaxQueryService, StaxQueryService>();

// 10. MCP Server with HTTP SSE Transport
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

// 11. Health Checks
builder.Services.AddHealthChecks()
    .AddCheck<KeyVaultHealthCheck>("keyvault", tags: new[] { "ready" })
    .AddRedis(
        builder.Configuration.GetConnectionString("Redis") ?? "",
        name: "redis",
        tags: new[] { "ready", "cache" });

// 12. Build Application
var app = builder.Build();

// 12. Middleware Pipeline
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseHttpsRedirection();
app.UseCors("StaxMcpPolicy");
app.UseRateLimiter();

// 13. Health Check Endpoints
app.MapHealthChecks("/health");
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false // Always healthy for liveness
});

// 14. MCP Endpoints
app.MapMcp();

// 15. Warmup: Pre-fetch secrets during startup
using (var scope = app.Services.CreateScope())
{
    var secretProvider = scope.ServiceProvider.GetRequiredService<ISecretProvider>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        logger.LogInformation("Pre-fetching API key from Key Vault...");
        await secretProvider.GetSecretAsync(
            app.Configuration["AzureKeyVault:SecretNames:StaxReadOnlyApiKey"] ?? "stax-readonly-api-key",
            CancellationToken.None);
        logger.LogInformation("API key successfully cached");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Failed to pre-fetch API key. Application may experience slow first request.");
    }
}

app.Run();
```

---

### 11.7 Environment-Specific Configuration

**Configuration Hierarchy:**

1. **appsettings.json** - Base configuration (committed to source control)
2. **appsettings.{Environment}.json** - Environment overrides (committed)
3. **Environment Variables** - Runtime secrets (Key Vault references, connection strings)
4. **Azure App Configuration** - Optional centralized config for multi-environment

**Development Environment:**

```json
// appsettings.Development.json
{
  "Logging": {
    "LogLevel": {
      "Default": "Debug",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Stax": {
    "BaseUrl": "https://apisandbox.fattlabs.com",
    "UseSandbox": true
  },
  "Cache": {
    "EnableCaching": true,
    "UseDistributed": false
  },
  "OpenTelemetry": {
    "SamplingRatio": 1.0
  }
}
```

**Production Environment:**

```json
// appsettings.Production.json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Stax": {
    "BaseUrl": "https://apiprod.fattlabs.com",
    "UseSandbox": false,
    "RateLimitPerMinute": 90
  },
  "Cache": {
    "EnableCaching": true,
    "UseDistributed": true
  },
  "OpenTelemetry": {
    "SamplingRatio": 0.1
  }
}
```

**Environment Variable Mapping (Container Apps):**

```bash
# Key Vault Reference
AzureKeyVault__VaultUri=https://stax-mcp-kv.vault.azure.net/

# Redis Connection (if using distributed cache)
ConnectionStrings__Redis=stax-mcp-redis.redis.cache.windows.net:6380,password=<key>,ssl=True

# Application Insights
ApplicationInsights__ConnectionString=InstrumentationKey=<key>;IngestionEndpoint=https://...

# Environment Identifier
ASPNETCORE_ENVIRONMENT=Production
```

**Azure App Configuration Integration (Optional):**

```csharp
// For centralized configuration across multiple environments
builder.Configuration.AddAzureAppConfiguration(options =>
{
    options
        .Connect(builder.Configuration["AppConfig:Endpoint"])
        .Select(KeyFilter.Any, builder.Environment.EnvironmentName)
        .ConfigureKeyVault(kv => kv.SetCredential(new DefaultAzureCredential()));
});
```

---

## 14. Development Phases

### Phase 0: Technical Validation (Sprint 0 - 1 week) ✅ 100% COMPLETE

**Purpose**: Validate critical assumptions and mitigate high-priority risks before implementation.

**MCP Protocol Validation:**

- ✅ Research and select .NET MCP SDK or protocol implementation (**COMPLETE - See docs/phase0/MCP-SDK-VALIDATION.md**)
  - **Selected SDK:** `ModelContextProtocol.AspNetCore` (NuGet preview)
  - **Rationale:** Official Microsoft+Anthropic SDK with HTTP SSE support
  - **Version:** 0.4.0-preview.1
  - **Documentation:** <https://github.com/modelcontextprotocol/csharp-sdk>
- ✅ Create proof-of-concept MCP server with SSE transport (**COMPLETE - See docs/phase0/POC-RESULTS.md**)
  - **POC Location:** `poc/StaxMcp.Poc/`
  - **Validated:** SDK installation, attribute-based patterns, ASP.NET Core integration, HTTP SSE endpoint (`/sse`)
  - **Echo Tool:** Successfully implemented with `[McpServerToolType]` and `[McpServerTool]` attributes
  - **Startup Performance:** <1 second cold start (Debug build)
  - **Next:** Test JSON-RPC message exchange with tools/list and tools/call
- ⏳ Validate MCP protocol compatibility and message format
  - Test JSON-RPC `tools/list` endpoint
  - Test JSON-RPC `tools/call` endpoint with echo tool
  - Validate JSON Schema generation for parameters
- ✅ Document selected SDK version and rationale

**Stax API Validation:**

- ✅ Obtain sandbox API credentials
- ✅ Test authentication mechanism (Bearer token)
- ✅ **CRITICAL**: Verify actual endpoint paths and structure:
  - Confirm `/transaction/{id}` vs `/transactions/{id}` (singular vs plural)
  - Verify `/payment-method/{id}` vs `/payment-methods/{id}` endpoint paths
  - Test actual query parameters for list endpoints (pagination, filters)
  - Document exact pagination mechanism (limit/offset vs page/size vs cursor-based)
  - Verify date filter parameter names (created_at_min/max vs from/to vs start_date/end_date)
  - Test response structures and field names (match data models to actual API responses)
- ✅ Validate GET endpoints work correctly from Transactions API (not Payments API)
- ✅ Test invoice status transitions and verify status field values
- ✅ Confirm rate limiting behavior (100 req/min)
- ✅ Test error responses and status codes (400, 401, 404, 422, 429, 500)
- ✅ Document any discrepancies between implementation plan assumptions and actual API behavior

**Container Performance Baseline:**

- ✅ Create minimal ASP.NET Core container
- ✅ Measure cold start time (target: <5s)
- ✅ Measure image size (target: <150MB)
- ✅ Test ReadyToRun (R2R) compilation impact
- ✅ Baseline DefaultAzureCredential initialization time (target: <30s)
- ✅ Test health check strategies (curl vs wget vs native probes)

**Distributed Rate Limiting Decision (ADR-001 - Accepted):**

- ✅ Evaluate options: Redis, ingress-level, or per-replica limits
- ✅ Document selected approach with trade-offs
- ✅ Create spike implementation if using Redis
- ✅ Create ADR for rate limiting strategy
- ✅ **Decision: Redis-Based Distributed Rate Limiting** ($15/month, shared with caching)

**Distributed Caching Decision (ADR-004 - Accepted):**

- ✅ Evaluate options: Redis, in-memory (single replica only), or no caching
- ✅ Document selected approach with cost/performance trade-offs
- ✅ If Redis selected, validate connection pooling and failover behavior
- ✅ Create ADR for caching strategy
- ✅ **Decision: Distributed Cache with Redis** (no additional cost, shared infrastructure)

**Health Check Strategy (ADR-005 - Accepted):**

- ✅ Evaluate options: curl/wget in container vs native Container Apps probes
- ✅ Document selected approach with image size impact
- ✅ Create ADR for health check strategy
- ✅ **Decision: Native Container Apps Health Probes** (saves ~8MB, reduces dependencies)

**Infrastructure as Code Setup:**

- ✅ Create ARM template structure with complete Azure resources
- ✅ Implement parameterized templates for dev/staging/prod environments
- ✅ Add PowerShell deployment automation with validation
- ✅ Implement passwordless authentication for all services (managed identity)
- ✅ Create comprehensive infrastructure documentation

**Security Validation:**

- ✅ Test DefaultAzureCredential timeout and retry behavior
- ✅ Validate Key Vault secret retrieval with error scenarios (404, timeout)
- ✅ Test secret caching expiration and refresh
- ✅ Document managed identity permission requirements

**Deliverables:**

- ✅ Technical validation report with findings (**See docs/phase0/PHASE0-SUMMARY.md**)
- ✅ Updated risk register with mitigations (**In PHASE0-SUMMARY.md**)
- ✅ Architecture decision records (ADRs) for critical choices (**See docs/phase0/adrs/**)
  - ✅ ADR-001: Rate Limiting Approach
  - ✅ ADR-002: MCP SDK Selection
  - ✅ ADR-004: Distributed Caching Strategy
  - ✅ ADR-005: Health Check Strategy
  - ✅ ADR-006: Passwordless Redis Authentication (Managed Identity)
  - ✅ ADR-007: Docker Compose Health Check Strategy (Orchestrator-level probes)
- ✅ Complete infrastructure implementation (**See infrastructure/ directory**)
  - ✅ Azure ARM templates with passwordless authentication
  - ✅ Kubernetes deployment manifests with RBAC
  - ✅ Docker Compose with Docker secrets
  - ✅ PowerShell deployment automation with health validation
  - ✅ Comprehensive infrastructure documentation and troubleshooting guides

**Phase 1 ADRs (Planned):**

- 📋 ADR-003: Container Performance Optimization (Phase 1 Week 1 - before Dockerfile work)
- ✅ Go/no-go recommendation for Phase 1 (**GO - See PHASE0-SUMMARY.md**)

### Phase 1: Foundation & Infrastructure (Sprint 1)

- ✅ Create solution structure and projects
- ✅ Create multi-stage Dockerfile with ReadyToRun compilation (based on Phase 0 ADR)
- ✅ Optimize Dockerfile layer caching (copy .csproj files before source)
- ✅ Create .dockerignore with comprehensive exclusions
- ✅ Set up Azure Key Vault integration with DefaultAzureCredential
- ✅ Configure DefaultAzureCredential timeout (90s) and retry logic
- ✅ Implement Key Vault secret provider with time-based cache expiration (1 hour)
- ✅ Implement Key Vault secret warmup in startup (pre-fetch API key)
- ✅ Add error handling for Key Vault operations (404, timeout, network errors)
- ✅ Configure OpenTelemetry with OTLP exporter and sampling strategy
- ✅ Set OpenTelemetry sampling rate (e.g., 10% for cost control)
- ✅ Implement Polly v8 resilience pipelines with read-optimized thresholds
- ✅ Implement distributed rate limiting (selected approach from Phase 0 ADR)
- ✅ Implement distributed response caching (selected approach from Phase 0 ADR)
- ✅ If Redis selected: Configure connection pooling, failover, and monitoring
- ✅ Create read-only StaxApiClient with pagination support (GET only)
- ✅ Add comprehensive error handling to StaxApiClient (429, 5xx, network errors)
- ✅ Set up logging and activity sources with sensitive data filtering
- ✅ Configure dependency injection with scoped lifetimes
- ✅ Add health check endpoints with Key Vault and Redis liveness checks
- ✅ Implement startup health check (DefaultAzureCredential + Key Vault + Redis)
- ✅ Configure health check probes in Container Apps (based on Phase 0 ADR)
- ✅ Set up dependency vulnerability scanning (Dependabot/Snyk)
- ✅ Pin all NuGet package versions with minimum version constraints
- ✅ Test Docker build locally and measure cold start time
- ✅ Validate distributed cache works correctly with multiple replicas (if applicable)

### Phase 2: Transaction Query Tools (Sprint 2)

- ✅ Implement transaction models and DTOs
- ✅ Create FluentValidation validators
- ✅ Implement StaxQueryService (transaction methods)
- ✅ Add custom metrics for transaction operations
- ✅ Implement transaction tools (Get, List)
- ✅ Implement payment method tools (Get, List)
- ✅ Unit tests with Moq/NSubstitute
- ✅ Integration tests with WireMock

### Phase 3: Invoice Query Tools (Sprint 3)

- ✅ Implement invoice models and DTOs
- ✅ Create invoice validators
- ✅ Implement invoice query methods
- ✅ Add custom metrics for invoice operations
- ✅ Implement invoice tools (Get, List, GetStatus)
- ✅ Unit and integration tests

### Phase 4: Reporting & Analytics (Sprint 4)

- ✅ Implement summary/aggregation models
- ✅ Add payment summary tool
- ✅ Add invoice summary tool
- ✅ Performance optimization with caching
- ✅ Load testing and optimization

### Phase 5: MCP Server & Deployment (Sprint 5)

- ✅ Implement MCP SSE endpoint
- ✅ Register all read-only tools
- ✅ Finalize health check endpoints
- ✅ End-to-end integration testing
- ✅ Create comprehensive documentation
- ✅ Complete ARM templates for all environments (dev, staging, prod)
- ✅ Create PowerShell deployment scripts with health validation
- ✅ Create GitHub Actions CI/CD pipeline for automated deployments
- ✅ Provision dev environment with ARM templates
- ✅ Set up CI/CD pipeline with container builds
- ✅ Push Docker images to Azure Container Registry (provisioned by ARM)
- ✅ Deploy application to Container Apps (provisioned by ARM)
- ✅ Verify managed identity and Key Vault access (configured by ARM)
- ✅ Configure Application Insights (provisioned by ARM)
- ✅ Set up container image vulnerability scanning
- ✅ Configure auto-scaling rules (defined in ARM)
- ✅ Provision staging and prod environments with ARM templates
- ✅ Document ARM deployment runbook

---

## 3. Security Considerations

### 3.1 Secrets Management

- ✅ Use Azure Key Vault for all API keys
- ✅ Enable Managed Identity (no credentials in code)
- ✅ Implement secret caching to reduce Key Vault calls
- ✅ Never log or expose API keys
- ✅ Use separate Key Vaults for dev/staging/production
- ✅ Enable soft-delete and purge protection on Key Vault

### 3.2 Read-Only Benefits

- ✅ No risk of unauthorized payments/refunds
- ✅ No invoice creation/modification vulnerabilities
- ✅ Simplified permission model
- ✅ Reduced attack surface
- ✅ Audit trail integrity preserved

### 3.3 Container Security

- ✅ Non-root container user (appuser)
- ✅ Minimal base image (aspnet:8.0 runtime only)
- ✅ Multi-stage builds (no build tools in runtime image)
- ✅ Image vulnerability scanning in CI/CD
- ✅ Image signing and verification
- ✅ No secrets baked into container images
- ✅ Read-only root filesystem where possible

### 3.4 Network Security

- ✅ HTTPS/TLS 1.2+ only
- ✅ Content Security Policy headers
- ✅ Rate limiting protection
- ✅ Input validation and sanitization
- ✅ Azure DDoS Protection (when deployed)

---

## 9. Observability & Monitoring

### 9.1 Key Metrics to Track

**Payment Metrics:**

- Query latency (p50, p95, p99)
- Query volume by type
- Cache hit/miss rates
- Error rates by error type

**Invoice Metrics:**

- Invoice query rates
- Status distribution
- Overdue invoice counts

**Infrastructure Metrics:**

- HTTP client request duration
- Polly retry counts
- Circuit breaker state changes
- Rate limiter queue depth
- Key Vault API latency
- Memory and CPU usage

### 9.2 Dashboards

**Operational Dashboard:**

- Request throughput
- Error rates
- P95/P99 latency
- Circuit breaker status

**Business Dashboard:**

- Payment query volumes
- Invoice status distribution
- Most queried resources
- Cache effectiveness

---

## 10. Testing Strategy

### 10.1 Unit Tests

- Mock external dependencies (IStaxApiClient, ISecretProvider)
- Test validation logic
- Test service layer business logic
- Test tool implementations
- Target: >80% code coverage

### 10.2 Integration Tests

- Use WireMock to simulate Stax API
- Test Polly retry/circuit breaker behavior
- Test caching mechanisms
- Test end-to-end flows

### 10.3 Sandbox Testing

- Test against Stax sandbox environment
- Validate real API responses
- Test rate limiting behavior
- Document test scenarios

---

## 12. Deployment Options

### 12.1 Azure Container Apps (Primary)

**Best for**: Containerized MCP servers, auto-scaling, cost efficiency

**Advantages:**

- Built-in managed identity support
- Auto-scaling based on HTTP traffic (scale-to-zero)
- Simpler than AKS, more flexible than App Service
- Pay only for actual usage
- Native Docker support

**Complete Deployment:**

```bash
# 1. Build and push image
az acr login --name yourregistry
docker build -t yourregistry.azurecr.io/stax-mcp:v1.0.0 .
docker push yourregistry.azurecr.io/stax-mcp:v1.0.0

# 2. Create Container Apps environment
az containerapp env create \
  --name env-stax-mcp \
  --resource-group rg-stax-mcp \
  --location eastus

# 3. Deploy container app
az containerapp create \
  --name stax-mcp \
  --resource-group rg-stax-mcp \
  --environment env-stax-mcp \
  --image yourregistry.azurecr.io/stax-mcp:v1.0.0 \
  --target-port 8080 \
  --ingress external \
  --min-replicas 1 \
  --max-replicas 10 \
  --system-assigned \
  --registry-server yourregistry.azurecr.io \
  --registry-identity system \
  --env-vars "AzureKeyVault__VaultUri=secretref:keyvault-uri" \
  --secrets "keyvault-uri=https://stax-mcp-kv.vault.azure.net/" \
  --cpu 0.5 \
  --memory 1Gi

# 4. Grant Key Vault permissions
IDENTITY=$(az containerapp show --name stax-mcp --resource-group rg-stax-mcp --query identity.principalId -o tsv)
az keyvault set-policy --name stax-mcp-kv --object-id $IDENTITY --secret-permissions get list
```

### 12.2 Azure Kubernetes Service (AKS)

**Best for**: Advanced orchestration, multi-tenant scenarios, complex networking

**When to use:**

- Need advanced networking (service mesh, custom ingress)
- Multiple interconnected microservices
- Custom resource management requirements
- Existing Kubernetes infrastructure

**Workload Identity Setup:**

AKS Workload Identity uses federated credentials to authenticate pods without secrets:

```bash
# 1. Enable Workload Identity on AKS cluster
az aks update \
  --resource-group rg-stax-mcp \
  --name aks-stax-mcp \
  --enable-oidc-issuer \
  --enable-workload-identity

# 2. Create user-assigned managed identity
az identity create \
  --name id-stax-mcp \
  --resource-group rg-stax-mcp

# 3. Grant Key Vault access to managed identity
IDENTITY_CLIENT_ID=$(az identity show --name id-stax-mcp --resource-group rg-stax-mcp --query clientId -o tsv)
IDENTITY_OBJECT_ID=$(az identity show --name id-stax-mcp --resource-group rg-stax-mcp --query principalId -o tsv)

az keyvault set-policy \
  --name stax-mcp-kv \
  --object-id $IDENTITY_OBJECT_ID \
  --secret-permissions get list

# 4. Create federated credential for Kubernetes service account
AKS_OIDC_ISSUER=$(az aks show --name aks-stax-mcp --resource-group rg-stax-mcp --query oidcIssuerProfile.issuerUrl -o tsv)

az identity federated-credential create \
  --name stax-mcp-federated \
  --identity-name id-stax-mcp \
  --resource-group rg-stax-mcp \
  --issuer $AKS_OIDC_ISSUER \
  --subject system:serviceaccount:default:stax-mcp-sa
```

**Kubernetes Deployment with Workload Identity:**

```yaml
apiVersion: v1
kind: ServiceAccount
metadata:
  name: stax-mcp-sa
  namespace: default
  annotations:
    azure.workload.identity/client-id: <IDENTITY_CLIENT_ID>
---
apiVersion: apps/v1
kind: Deployment
metadata:
  name: stax-mcp
spec:
  replicas: 3
  selector:
    matchLabels:
      app: stax-mcp
  template:
    metadata:
      labels:
        app: stax-mcp
        azure.workload.identity/use: "true"  # Enable workload identity
    spec:
      serviceAccountName: stax-mcp-sa
      containers:
      - name: stax-mcp
        image: yourregistry.azurecr.io/stax-mcp:v1.0.0
        ports:
        - containerPort: 8080
        env:
        - name: AzureKeyVault__VaultUri
          value: "https://stax-mcp-kv.vault.azure.net/"
        # No AZURE_CLIENT_ID or AZURE_TENANT_ID needed - workload identity handles this
        resources:
          requests:
            memory: "512Mi"
            cpu: "500m"
          limits:
            memory: "1Gi"
            cpu: "1000m"
```

**Benefits of Workload Identity:**

- ✅ No secrets in Kubernetes manifests
- ✅ Automatic token rotation
- ✅ RBAC-based access to Azure resources
- ✅ Audit trail in Azure AD
- ✅ Works seamlessly with DefaultAzureCredential

### 12.3 Azure App Service (Alternative)

**Best for**: Teams without Docker expertise, simpler deployment model

```bash
az webapp create --name stax-mcp --resource-group rg-stax-mcp --plan plan-stax-mcp
az webapp identity assign --name stax-mcp --resource-group rg-stax-mcp

# Deploy as zip
dotnet publish -c Release -o ./publish
cd publish && zip -r ../publish.zip . && cd ..
az webapp deploy --resource-group rg-stax-mcp --name stax-mcp --src-path ./publish.zip
```

---

## 15. Success Criteria

### 15.1 Functional Requirements

- ✅ All 9 tools function correctly
- ✅ Proper pagination for list operations (mechanism documented)
- ✅ Filtering and date ranges work as expected
- ✅ Secrets retrieved securely from Key Vault
- ✅ Distributed tracing captures all operations
- ✅ MCP protocol compliance verified
- ✅ Stax API authentication validated in sandbox

### 15.2 Non-Functional Requirements

- ✅ P95 latency < 1s for cached queries
- ✅ P95 latency < 2s for non-cached queries
- ✅ Cache hit rate > 60%
- ✅ 99.9% uptime (excluding Stax API outages)
- ✅ Test coverage > 80%
- ✅ Zero API key exposures in logs
- ✅ **Container cold start < 5 seconds**
- ✅ **Container image size < 150MB**
- ✅ **Zero HTTP 429 errors from Stax API (rate limit compliance)**
- ✅ **DefaultAzureCredential initialization < 30 seconds**
- ✅ **All dependencies with known CVEs patched within 7 days**

### 15.3 Performance Targets

- ✅ Handle 1000+ queries per minute
- ✅ Response caching reduces API calls by 50%+
- ✅ Circuit breaker prevents cascading failures
- ✅ Graceful degradation during Stax API issues
- ✅ **Distributed rate limiting enforces global 90 req/min limit**
- ✅ **OpenTelemetry overhead < 5% of request latency**
- ✅ **Memory usage < 512MB per replica under normal load**

### 15.4 Security Requirements

- ✅ No secrets in container images or source code
- ✅ Non-root container execution
- ✅ Container image vulnerability scan passes (zero critical/high CVEs)
- ✅ TLS 1.2+ enforced for all external connections
- ✅ Key Vault soft-delete and purge protection enabled
- ✅ Managed identity used for all Azure service authentication

---

## 16. Risk Management

### 16.1 High-Priority Risks

#### Risk 1: MCP Protocol Compatibility

- **Impact**: High - Core functionality failure
- **Likelihood**: Medium - .NET MCP ecosystem less mature than Python/TypeScript
- **Mitigation**: Phase 0 validation with SDK selection and proof-of-concept
- **Contingency**: Implement custom SSE handler if no suitable SDK exists

#### Risk 2: Stax API Authentication Assumptions

- **Impact**: High - Cannot access API without correct auth
- **Likelihood**: Low - Bearer token is standard, but details may vary
- **Mitigation**: Phase 0 sandbox testing with real credentials
- **Contingency**: Adjust auth implementation based on sandbox findings

#### Risk 3: Container Performance (Cold Start)

- **Impact**: High - Poor UX, potential health check failures
- **Likelihood**: Medium - .NET containers can be slow without optimization
- **Mitigation**: ReadyToRun compilation, minimal base image, startup warmup
- **Contingency**: Move to Azure App Service if container performance unacceptable

#### Risk 4: Distributed Rate Limiting

- **Impact**: Critical - API blocks from 429 errors, service outage
- **Likelihood**: High - In-memory limiter fails with >1 replica
- **Mitigation**: Phase 0 decision (Redis/ingress/architecture change)
- **Contingency**: Force max-replicas=1 until distributed solution implemented

#### Risk 5: Managed Identity Cold Start

- **Impact**: High - Health check failures, container restart loops
- **Likelihood**: Medium - DefaultAzureCredential can timeout on first call
- **Mitigation**: 90s timeout, secret pre-fetch during startup, health check grace period
- **Contingency**: Fall back to connection string auth for Key Vault (less secure)

### 16.2 Medium-Priority Risks

#### Risk 6: Pagination Mechanism Unknown

- **Impact**: Medium - Incorrect data retrieval, incomplete results
- **Likelihood**: Low - API documentation should specify
- **Mitigation**: Phase 0 API testing with large result sets
- **Contingency**: Support multiple pagination styles (cursor, offset, link-based)

#### Risk 7: Circuit Breaker Thresholds

- **Impact**: Medium - False positives or late failure detection
- **Likelihood**: Medium - Read-only operations have different patterns
- **Mitigation**: Load testing in Phase 4, tuning based on metrics
- **Contingency**: Make thresholds configurable for runtime adjustment

#### Risk 8: OpenTelemetry Cost

- **Impact**: Medium - High Application Insights costs
- **Likelihood**: Medium - Full tracing can generate significant telemetry
- **Mitigation**: Implement sampling strategy (10% in Phase 1)
- **Contingency**: Reduce sampling rate or disable non-critical instrumentation

#### Risk 9: Cache Invalidation

- **Impact**: Medium - Stale data served to users
- **Likelihood**: Low - Read-only reduces inconsistency risk
- **Mitigation**: Conservative TTLs (2-15 minutes), document staleness SLA
- **Contingency**: Add manual cache clear endpoint for emergency refresh

#### Risk 10: Dependency Vulnerabilities

- **Impact**: Medium - Security vulnerabilities, compliance failures
- **Likelihood**: High - New CVEs discovered regularly
- **Mitigation**: Dependabot/Snyk in CI/CD, 7-day patching SLA
- **Contingency**: Automated PR creation and regression testing for patches

### 16.3 Risk Monitoring

**Continuous Monitoring:**

- Application Insights alerts for 429 rate limit errors (threshold: 0)
- Container cold start time dashboard (threshold: <5s)
- DefaultAzureCredential initialization time metric
- Dependency vulnerability scan in CI/CD (fail on critical/high)
- Weekly risk register review during sprints

**Risk Review Cadence:**

- Daily: Check Application Insights for new error patterns
- Weekly: Review dependency scan results and risk register
- Monthly: Update risk likelihood/impact based on production metrics
- Post-Incident: Add new risks identified during incident response

### 16.4 Decision Records

**Phase 0 ADRs (All Accepted - 100% Complete)** ✅:

**ADR-001: Rate Limiting Approach** - Status: **Accepted**

- Decision: **Option 2 - Redis-Based Distributed Rate Limiting**
- Context: Multi-replica auto-scaling requires distributed rate limiting
- Implementation: Azure Cache for Redis Basic C0, 90 req/min sliding window, connection pooling
- Cost: $15/month (shared with distributed caching)
- Status: **Accepted** - Ready for Phase 1 implementation

**ADR-002: MCP SDK Selection** - Status: **Accepted**

- Decision: **ModelContextProtocol.AspNetCore v0.4.0-preview.1**
- Context: Official Microsoft+Anthropic SDK with HTTP SSE support
- Validation: POC completed, attribute-based patterns validated
- Status: **Accepted** - Proven in Phase 0 POC

**ADR-004: Distributed Caching Strategy** - Status: **Accepted**

- Decision: **Option 2 - Distributed Cache with Redis**
- Context: Shared cache across replicas for higher hit rates (60%+)
- Implementation: Same Redis instance as rate limiting, 2-15 minute TTLs
- Cost: $0 additional (shared infrastructure, total $15/month)
- Status: **Accepted** - Ready for Phase 1 implementation

**ADR-005: Health Check Strategy** - Status: **Accepted**

- Decision: **Option 2 - Native Container Apps Health Probes**
- Context: Minimize image size and dependencies
- Implementation: /health/live (liveness), /health/ready (Key Vault + Redis checks)
- Benefits: Saves ~8MB, reduces attack surface, native orchestrator integration
- Status: **Accepted** - Ready for Phase 1 implementation

**Phase 1 ADRs (Planned)** 📋:

**ADR-003: Container Performance Optimization** - Status: **Planned**

- Timing: **Phase 1 Week 1 (before Dockerfile implementation)**
- Context: Need <5s cold start and <150MB image size
- Alternatives: ReadyToRun (fast startup, larger image), Tiered (smaller, slower), Trimming (smallest, risky)
- Priority: Create ADR before container build work begins
- Status: **Planned** for Phase 1 Week 1

---

## 13. Infrastructure as Code (ARM Templates)

### 13.1 ARM Template Strategy

**Design Principles:**

- **Environment Isolation**: Each environment (dev/staging/prod) is completely self-contained in a single resource group
- **Single Resource Group**: All Azure resources for an environment exist in one resource group for easy management and cleanup
- **Parameterization**: Environment-specific configuration via parameter files
- **Passwordless Security**: Managed identities and RBAC throughout - zero secrets in configuration
- **Immutable Infrastructure**: Treat infrastructure as disposable and reproducible
- **Environment Separation**: No shared resources between environments - complete isolation for safety
- **Azure-Native**: Direct Azure API access ensures immediate feature availability (e.g., Redis API 2024-03-01)

#### Future Consideration: Migration to Bicep

While ARM templates provide a solid foundation, consider migrating to Bicep in the future for improved developer experience:

- ✅ **When to consider**: Infrastructure complexity increases significantly (10+ resources, frequent changes)
- ✅ **Migration effort**: Automated decompiler available (`az bicep decompile`), 4-7 hours for cleanup and testing
- ✅ **Benefits**: Cleaner syntax, symbolic references, strong type safety, automatic dependency management
- ✅ **Zero risk**: Bicep compiles to ARM JSON - same deployment engine, same API version support
- ✅ **Immediate value**: 75% reduction in code verbosity, better IntelliSense, easier code reviews
- ❌ **Not urgent now**: Current ARM implementation is production-ready with only 7 resources

### 13.2 ARM Template Structure

**Location**: `infrastructure/azure/`

**Core Template** (`template.json`):

The main ARM template provisions all resources for an environment in a single deployment:

- **Log Analytics Workspace** - Centralized logging and diagnostics
- **Application Insights** - Application performance monitoring and telemetry
- **Azure Cache for Redis** - Distributed caching and rate limiting with passwordless authentication (API 2024-03-01)
- **Azure Key Vault** - Secure secrets storage with RBAC access
- **Container Registry** - Docker image storage with managed identity access
- **Container Apps Environment** - Serverless container hosting platform
- **Container App** - Application deployment with auto-scaling (1-10 replicas)
- **Role Assignments** - RBAC permissions for managed identity access to ACR, Key Vault, and Redis

**Key Features**:

```json
{
  "resources": [
    {
      "type": "Microsoft.App/containerApps",
      "identity": {
        "type": "SystemAssigned"
      },
      "properties": {
        "configuration": {
          "ingress": {
            "external": true,
            "targetPort": 8080
          }
        },
        "template": {
          "scale": {
            "minReplicas": 1,
            "maxReplicas": 10,
            "rules": [
              {
                "name": "http-scaling",
                "http": {
                  "metadata": {
                    "concurrentRequests": "100"
                  }
                }
              }
            ]
          }
        }
      }
    }
  ]
}
```

**Security Architecture**:

- **Zero Secrets**: All authentication uses managed identity - no connection strings or passwords
- **Redis Authentication**: Passwordless via access policy assignments (RedisContributor role)
- **Key Vault RBAC**: Key Vault Secrets User role for runtime secret access
- **ACR Access**: AcrPull role assignment for image deployment

### 13.3 Parameter Files

**Environment Configuration** (`parameters.<env>.json`):

Each environment (dev, staging, prod) uses a separate parameter file with environment-specific values:

**Development** (`parameters.dev.json`):

```json
{
  "$schema": "https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#",
  "contentVersion": "1.0.0.0",
  "parameters": {
    "environment": {
      "value": "dev"
    },
    "location": {
      "value": "eastus"
    },
    "containerAppMinReplicas": {
      "value": 1
    },
    "containerAppMaxReplicas": {
      "value": 3
    },
    "containerAppCpu": {
      "value": "0.5"
    },
    "containerAppMemory": {
      "value": "1Gi"
    },
    "redisSku": {
      "value": "Basic"
    },
    "redisCapacity": {
      "value": 0
    },
    "keyVaultSku": {
      "value": "standard"
    },
    "containerRegistrySku": {
      "value": "Basic"
    }
  }
}
```

**Production** (`parameters.prod.json`):

```json
{
  "$schema": "https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#",
  "contentVersion": "1.0.0.0",
  "parameters": {
    "environment": {
      "value": "prod"
    },
    "location": {
      "value": "eastus"
    },
    "containerAppMinReplicas": {
      "value": 3
    },
    "containerAppMaxReplicas": {
      "value": 10
    },
    "containerAppCpu": {
      "value": "1.0"
    },
    "containerAppMemory": {
      "value": "2Gi"
    },
    "redisSku": {
      "value": "Standard"
    },
    "redisCapacity": {
      "value": 1
    },
    "keyVaultSku": {
      "value": "premium"
    },
    "containerRegistrySku": {
      "value": "Standard"
    }
  }
}
```

**Resource Group Organization:**

```mermaid
graph TB
    subgraph Dev["rg-stax-mcp-dev<br/><i>Single resource group for dev</i>"]
        DevLaw["law-stax-mcp-dev<br/><i>Log Analytics Workspace</i>"]
        DevAppI["appi-stax-mcp-dev<br/><i>Application Insights</i>"]
        DevRedis["redis-stax-mcp-dev<br/><i>Azure Cache for Redis</i>"]
        DevKV["kv-stax-mcp-dev<br/><i>Key Vault</i>"]
        DevACR["acrstaxmcpdev<br/><i>Container Registry</i>"]
        DevCAE["cae-stax-mcp-dev<br/><i>Container Apps Environment</i>"]
        DevCA["ca-stax-mcp-dev<br/><i>Container App</i>"]
    end

    subgraph Staging["rg-stax-mcp-staging<br/><i>Single resource group for staging</i>"]
        StageLaw["law-stax-mcp-staging"]
        StageAppI["appi-stax-mcp-staging"]
        StageRedis["redis-stax-mcp-staging"]
        StageKV["kv-stax-mcp-staging"]
        StageACR["acrstaxmcpstaging"]
        StageCAE["cae-stax-mcp-staging"]
        StageCA["ca-stax-mcp-staging"]
    end

    subgraph Prod["rg-stax-mcp-prod<br/><i>Single resource group for prod</i>"]
        ProdLaw["law-stax-mcp-prod"]
        ProdAppI["appi-stax-mcp-prod"]
        ProdRedis["redis-stax-mcp-prod"]
        ProdKV["kv-stax-mcp-prod"]
        ProdACR["acrstaxmcpprod"]
        ProdCAE["cae-stax-mcp-prod"]
        ProdCA["ca-stax-mcp-prod"]
    end

    style Dev fill:#e3f2fd,stroke:#1976d2,stroke-width:2px
    style Staging fill:#fff3e0,stroke:#f57c00,stroke-width:2px
    style Prod fill:#e8f5e9,stroke:#388e3c,stroke-width:2px
```

### 13.4 Deployment Automation

**PowerShell Deployment Script** (`infrastructure/azure/deploy.ps1`):

```powershell
param(
    [Parameter(Mandatory=$true)]
    [string]$Environment,

    [Parameter(Mandatory=$false)]
    [string]$Location = "eastus",

    [Parameter(Mandatory=$false)]
    [string]$SubscriptionId
)

# Set subscription if provided
if ($SubscriptionId) {
    az account set --subscription $SubscriptionId
}

# Variables
$resourceGroupName = "rg-stax-mcp-$Environment"
$templateFile = "template.json"
$parametersFile = "parameters.$Environment.json"

# Create resource group
Write-Host "Creating resource group: $resourceGroupName" -ForegroundColor Green
az group create `
    --name $resourceGroupName `
    --location $Location

# Deploy ARM template
Write-Host "Deploying ARM template..." -ForegroundColor Green
$deployment = az deployment group create `
    --resource-group $resourceGroupName `
    --template-file $templateFile `
    --parameters $parametersFile `
    --output json | ConvertFrom-Json

# Get Container App FQDN
$containerAppFqdn = $deployment.properties.outputs.containerAppFqdn.value

Write-Host "Deployment complete!" -ForegroundColor Green
Write-Host "Container App URL: https://$containerAppFqdn" -ForegroundColor Cyan

# Wait for app to be ready
Write-Host "Waiting 30 seconds for app to start..." -ForegroundColor Yellow
Start-Sleep -Seconds 30

# Validate health endpoint
Write-Host "Checking health endpoint..." -ForegroundColor Green
try {
    $healthResponse = Invoke-WebRequest -Uri "https://$containerAppFqdn/health" -UseBasicParsing
    if ($healthResponse.StatusCode -eq 200) {
        Write-Host "✅ Health check passed!" -ForegroundColor Green
    }
} catch {
    Write-Host "⚠️  Health check failed: $_" -ForegroundColor Yellow
}
```

### 13.5 CI/CD Integration

**GitHub Actions Workflow** (`.github/workflows/azure-deploy.yml`):

```yaml
name: Azure ARM Deployment

on:
  pull_request:
    paths:
      - 'infrastructure/azure/**'
  push:
    branches:
      - main
    paths:
      - 'infrastructure/azure/**'

jobs:
  validate:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4

      - name: Azure Login
        uses: azure/login@v1
        with:
          creds: ${{ secrets.AZURE_CREDENTIALS }}

      - name: Validate ARM Template
        working-directory: infrastructure/azure
        run: |
          az deployment group validate \
            --resource-group rg-stax-mcp-dev \
            --template-file template.json \
            --parameters parameters.dev.json

  deploy:
    needs: validate
    if: github.ref == 'refs/heads/main'
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4

      - name: Azure Login
        uses: azure/login@v1
        with:
          creds: ${{ secrets.AZURE_CREDENTIALS }}

      - name: Deploy to Dev
        working-directory: infrastructure/azure
        run: |
          ./deploy.ps1 -Environment dev
```

### 13.6 Deployment Workflow

**Initial Setup:**

```powershell
# 1. Azure CLI login
az login
az account set --subscription "<subscription-id>"

# 2. Deploy to development environment
cd infrastructure/azure
./deploy.ps1 -Environment dev -Location eastus
```

**Azure CLI Deployment:**

```bash
# 1. Validate template
az deployment group validate \
  --resource-group rg-stax-mcp-dev \
  --template-file infrastructure/azure/template.json \
  --parameters infrastructure/azure/parameters.dev.json

# 2. Deploy infrastructure
az deployment group create \
  --resource-group rg-stax-mcp-dev \
  --template-file infrastructure/azure/template.json \
  --parameters infrastructure/azure/parameters.dev.json \
  --output table

# 3. Get outputs
az deployment group show \
  --resource-group rg-stax-mcp-dev \
  --name template \
  --query properties.outputs
```

**Environment Cleanup:**

```bash
# Delete entire environment - all resources in one resource group
az group delete --name rg-stax-mcp-dev --yes --no-wait
```

**Application Deployment:**

```bash
# 1. Build and push Docker image
az acr login --name acrstaxmcpdev
docker build -t acrstaxmcpdev.azurecr.io/stax-mcp:v1.0.0 .
docker push acrstaxmcpdev.azurecr.io/stax-mcp:v1.0.0

# 2. Container App auto-updates (new image deployment triggers revision)
# No additional steps needed - Container Apps pulls latest image
```

**Environment Promotion:**

```powershell
# Deploy to staging
./deploy.ps1 -Environment staging -Location eastus

# Deploy to production (manual approval recommended)
./deploy.ps1 -Environment prod -Location eastus
```

### 13.7 Security Best Practices

**Passwordless Architecture:**

- ✅ **Zero secrets in configuration** - All authentication uses managed identity
- ✅ Redis authentication via access policy assignments (API 2024-03-01)
- ✅ Key Vault RBAC with Key Vault Secrets User role
- ✅ ACR access with AcrPull role assignment
- ✅ Application Insights connection via managed identity

**Secrets Management:**

- ✅ Never commit parameter files with production values
- ✅ Use Azure Key Vault for runtime secrets (Stax API keys)
- ✅ Use parameter files for non-sensitive configuration only
- ✅ Store sensitive parameters in Azure DevOps variable groups or GitHub Secrets

**Access Control:**

- ✅ Use service principals with least privilege **for CI/CD pipelines only** (ARM deployments)
- ✅ **Never use service principals for application runtime** - use Managed Identity instead
- ✅ Enable Azure RBAC for all resource access
- ✅ Require pull request reviews for infrastructure changes
- ✅ Separate service principals per environment (dev/staging/prod) for deployment isolation
- ✅ Service principal secrets stored in GitHub Secrets/Azure DevOps variable groups, never in code

**Deployment Protection:**

- ✅ Always validate ARM templates before deployment
- ✅ Use deployment tags for tracking and auditing
- ✅ Implement approval gates for production deployments
- ✅ Maintain deployment history for rollback capability

### 13.8 ARM Template Outputs

**Key Outputs** (defined in `template.json`):

```json
{
  "outputs": {
    "containerAppFqdn": {
      "type": "string",
      "value": "[reference(resourceId('Microsoft.App/containerApps', variables('containerAppName'))).configuration.ingress.fqdn]",
      "metadata": {
        "description": "FQDN of the Container App"
      }
    },
    "keyVaultUri": {
      "type": "string",
      "value": "[reference(resourceId('Microsoft.KeyVault/vaults', variables('keyVaultName'))).vaultUri]",
      "metadata": {
        "description": "URI of the Azure Key Vault"
      }
    },
    "acrLoginServer": {
      "type": "string",
      "value": "[reference(resourceId('Microsoft.ContainerRegistry/registries', variables('acrName'))).loginServer]",
      "metadata": {
        "description": "Login server URL for ACR"
      }
    },
    "appInsightsConnectionString": {
      "type": "string",
      "value": "[reference(resourceId('Microsoft.Insights/components', variables('appInsightsName'))).connectionString]",
      "metadata": {
        "description": "Application Insights connection string"
      }
    },
    "containerAppIdentityId": {
      "type": "string",
      "value": "[reference(resourceId('Microsoft.App/containerApps', variables('containerAppName')), '2024-03-01', 'Full').identity.principalId]",
      "metadata": {
        "description": "Managed identity principal ID for Container App"
      }
    }
  }
}
```

---

## Appendix A: Stax API Reference

**Base URL**: `https://apiprod.fattlabs.com`
**Authentication**: `Authorization: Bearer {API_KEY}`
**Rate Limit**: 100 requests/minute
**Documentation**: <https://api-docs.staxpayments.com/>

**API Organization**:

- **[Transactions API](https://api-docs.staxpayments.com/reference/transactions)** - Read-only transaction/payment data
- **[Invoices API](https://api-docs.staxpayments.com/reference/invoices)** - Invoice querying and status
- **[Payment Methods API](https://api-docs.staxpayments.com/reference/payment-methods)** - Stored payment method details
- **[Payments API](https://api-docs.staxpayments.com/reference/payments)** - Write operations (NOT USED - excluded from this read-only server)

**Key Read-Only Endpoints** (used by this MCP server):

- `GET /transaction/{id}` - Get transaction details
- `GET /transactions` - List transactions with filters
- `GET /invoice/{id}` - Get invoice details
- `GET /invoices` - List invoices with filters
- `GET /payment-method/{id}` - Get payment method details
- `GET /payment-methods` - List customer payment methods

**Query Parameters** (common across list endpoints):

- Pagination: `limit`, `offset` (verify actual implementation during Phase 0)
- Date filters: `created_at_min`, `created_at_max` (verify parameter names)
- Status filters: `status` (for invoices)
- Customer filters: `customer_id`

---

## Appendix B: Azure Resources Required

### Resource Group Architecture

**Design Principle**: Each environment is **completely self-contained** in a single resource group.

**Benefits:**

- ✅ Easy environment cleanup (delete entire resource group)
- ✅ Clear cost tracking per environment
- ✅ No cross-environment dependencies or shared resources
- ✅ Safe to destroy/recreate entire environments
- ✅ Simplified RBAC (grant permissions at resource group level)
- ✅ Environment isolation for security and compliance

### Primary Deployment (Container Apps - ARM Templates)

**Per-Environment Resource Group** (e.g., `rg-stax-mcp-dev`):

**Core Resources** (all in same resource group):

1. **Azure Container Registry** - Docker image storage
2. **Azure Container Apps Environment** - Container orchestration
3. **Azure Key Vault** - Secure secret storage
4. **Application Insights** - APM and monitoring
5. **Log Analytics Workspace** - Log aggregation
6. **Azure Cache for Redis** - Distributed caching and rate limiting with passwordless authentication
7. **Container App** - The MCP server application with system-assigned managed identity

**Optional Resources** (can be added to environment RG as needed):

- **Azure Front Door** - Global load balancing and CDN
- **Azure DDoS Protection** - DDoS mitigation
- **Azure Monitor Workbooks** - Custom dashboards

**Example Resource Groups:**

```mermaid
graph LR
    Dev["rg-stax-mcp-dev<br/><i>Dev: All dev environment resources</i>"]
    Staging["rg-stax-mcp-staging<br/><i>Staging: All staging environment resources</i>"]
    Prod["rg-stax-mcp-prod<br/><i>Prod: All production environment resources</i>"]

    style Dev fill:#e3f2fd,stroke:#1976d2,stroke-width:2px
    style Staging fill:#fff3e0,stroke:#f57c00,stroke-width:2px
    style Prod fill:#e8f5e9,stroke:#388e3c,stroke-width:2px
```

### Resource Summary

| Resource | Purpose | Required | Environment |
|----------|---------|----------|-------------|
| Resource Group | Logical grouping | ✅ Yes | All |
| Container Registry | Image storage | ✅ Yes | All |
| Container Apps | App hosting | ✅ Yes | All |
| Key Vault | Secrets management | ✅ Yes | All |
| Redis | Caching & rate limiting | ✅ Yes | All |
| Log Analytics | Log aggregation | ✅ Yes | All |
| App Insights | Monitoring | ✅ Yes | All |
| Front Door | CDN/Global LB | ❌ Optional | Prod |
| DDoS Protection | DDoS mitigation | ❌ Optional | Prod |

---

**Document Version**: 1.1
**Last Updated**: October 7, 2025
**Next Review Date**: After Phase 0 completion
