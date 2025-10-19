using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StaxMcp.Core.Configuration;
using OpenTelemetry.Trace;

namespace StaxMcp.Infrastructure.Clients;

/// <summary>
/// Stax API client implementation with bearer token authentication
/// Read-only operations only (GET requests)
/// </summary>
public class StaxApiClient : IStaxApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ISecretProvider _secretProvider;
    private readonly StaxApiOptions _options;
    private readonly ILogger<StaxApiClient> _logger;
    private readonly JsonSerializerOptions _jsonOptions;
    private static readonly ActivitySource ActivitySource = new("StaxMcp.Infrastructure.StaxApiClient");

    private string? _cachedApiKey;
    private DateTime _apiKeyExpiration = DateTime.MinValue;
    private readonly SemaphoreSlim _apiKeyLock = new(1, 1);

    public StaxApiClient(
        HttpClient httpClient,
        ISecretProvider secretProvider,
        IOptions<StaxApiOptions> options,
        ILogger<StaxApiClient> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _secretProvider = secretProvider ?? throw new ArgumentNullException(nameof(secretProvider));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Configure HttpClient base address
        _httpClient.BaseAddress = new Uri(_options.BaseUrl);
        _httpClient.Timeout = TimeSpan.FromSeconds(_options.RequestTimeoutSeconds);

        // JSON serialization options
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        };

        _logger.LogInformation(
            "StaxApiClient initialized with base URL: {BaseUrl}",
            _options.BaseUrl);
    }

    public async Task<T> GetAsync<T>(string endpoint, CancellationToken cancellationToken = default)
    {
        return await GetAsync<T>(endpoint, new Dictionary<string, string>(), cancellationToken);
    }

    private string? FixStaxJsonInconsistencies(string? rawText)
    {
        if (rawText == null) return null;

         // Handle inconsistencies in how Stax returns JSON-serialized data
        rawText = rawText.Replace("\"options\":[]", "\"options\": null");
        rawText = rawText.Replace("\"meta\":[]", "\"meta\": null");
        rawText = rawText.Replace("\"payment_meta\":[]", "\"payment_meta\": null");
        rawText = rawText.Replace("\"gravatar\":false", "\"gravatar\": \"\"");
        rawText = rawText.Replace("\"tags\":{}", "\"tags\": []");
        rawText = rawText.Replace("\"nmi\":[]", "\"nmi\": null");

        // Convert JSON-serialized strings to numbers
        string pattern = "(?<=\"[a-zA-Z]+\":\\s*\"-+)^\\d+(\\.\\d+)(?=\")";
        rawText = Regex.Replace(rawText, pattern, match => match.Value.Replace("\"", String.Empty));
        var regex = new Regex("(?<=\"(price|quantity)\":\\s*)\"\\-?[$0-9,.]+\\s*\"");
        rawText = regex.Replace(rawText, match => match.Value.Replace("\"", String.Empty));
        regex = new Regex("(?<=\"(price|quantity)\":\\s*)\\-?\\.\\d+\\s*"); // Fix decimals written as ".1" instead of "0.1"
        rawText = regex.Replace(rawText, match => { return Decimal.Parse(match.Value).ToString(); });
        regex = new Regex("(?<=\"(price|quantity)\":)\"\"");
        rawText = regex.Replace(rawText, match => match.Value.Replace("\"\"", "0"));

        // Convert JSON-serialized numbers to strings
        string quotedCapture = "\"$&\"";
        pattern = @"(?<=""id"":)\s*\d+";
        rawText = Regex.Replace(rawText, pattern, quotedCapture);
        pattern = @"(?<=""token"":)\s*\d+";
        rawText = Regex.Replace(rawText, pattern, quotedCapture);
        pattern = @"(?<=""AuthCode"":)\s*\d+";
        rawText = Regex.Replace(rawText, pattern, quotedCapture);

        // Clean up trailing dots
        var dotRegEx = new Regex("\\.[,}]");
        rawText = dotRegEx.Replace(rawText, match => match.Value.Replace(".", String.Empty));

        // More cleanup
        rawText = rawText.Replace("\"gateway_specific_response_fields\":[]", "\"gateway_specific_response_fields\": null"); // Handle model-breaking response from Stax
        rawText = rawText.Replace(":\" 1\"", ":1");

        return rawText;
    }

    public async Task<T> GetAsync<T>(
        string endpoint,
        IDictionary<string, string> queryParams,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySource.StartActivity("StaxApi.GetAsync");
        activity?.SetTag("http.method", "GET");
        activity?.SetTag("stax.endpoint", endpoint);

        try
        {
            // Ensure API key is available
            await EnsureAuthenticationAsync(cancellationToken);

            // Build request URL with query parameters
            var requestUrl = BuildRequestUrl(endpoint, queryParams);
            activity?.SetTag("http.url", requestUrl);

            _logger.LogDebug(
                "Executing GET request to Stax API: {Url}",
                requestUrl);

            // Create request with authorization and accept headers
            using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cachedApiKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            // Execute GET request
            var response = await _httpClient.SendAsync(request, cancellationToken);

            // Handle response
            if (!response.IsSuccessStatusCode)
            {
                await HandleErrorResponseAsync(response, cancellationToken);
            }

            // Deserialize successful response
            var content = await response.Content.ReadAsStringAsync(cancellationToken);

            try
            {
                var cleanContent = FixStaxJsonInconsistencies(content);
                var result = JsonSerializer.Deserialize<T>(cleanContent, _jsonOptions);
                    ?? throw new InvalidOperationException("Deserialization returned null");

                activity?.SetStatus(ActivityStatusCode.Ok);
                _logger.LogDebug(
                    "Successfully retrieved data from {Endpoint}",
                    endpoint);

                return result;
            }
            catch (JsonException jsonEx)
            {
                _logger.LogError(
                    jsonEx,
                    "Failed to deserialize JSON response from {Endpoint}. Raw content: {Content}",
                    endpoint,
                    content.Length > 10000 ? content.Substring(0, 10000) + "... (truncated)" : content);
                throw new InvalidOperationException(
                    $"Failed to deserialize response from {endpoint}: {jsonEx.Message}. Raw JSON: {content}",
                    jsonEx);
            }
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            _logger.LogError(
                ex,
                "Error executing GET request to {Endpoint}",
                endpoint);
            throw;
        }
    }

    private async Task EnsureAuthenticationAsync(CancellationToken cancellationToken)
    {
        // Check if cached API key is still valid (cached for 1 hour)
        if (_cachedApiKey != null && DateTime.UtcNow < _apiKeyExpiration)
        {
            return;
        }

        // Acquire lock to prevent multiple concurrent API key retrievals
        await _apiKeyLock.WaitAsync(cancellationToken);
        try
        {
            // Double-check after acquiring lock
            if (_cachedApiKey != null && DateTime.UtcNow < _apiKeyExpiration)
            {
                return;
            }

            _logger.LogDebug("Retrieving Stax API key from secret provider");

            // Retrieve API key from file (Docker secrets) or Key Vault
            _cachedApiKey = await _options.GetApiKeyAsync(_secretProvider);

            if (string.IsNullOrWhiteSpace(_cachedApiKey))
            {
                throw new InvalidOperationException(
                    $"Failed to retrieve API key: {_options.ApiKeySecretName}");
            }

            // Cache for 1 hour
            _apiKeyExpiration = DateTime.UtcNow.AddHours(1);

            _logger.LogInformation("Successfully cached API key for bearer token authentication");
        }
        finally
        {
            _apiKeyLock.Release();
        }
    }

    private static string BuildRequestUrl(string endpoint, IDictionary<string, string> queryParams)
    {
        if (queryParams == null || queryParams.Count == 0)
        {
            return endpoint;
        }

        var queryString = string.Join("&",
            queryParams.Select(kvp => $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value)}"));

        return $"{endpoint}?{queryString}";
    }

    private async Task HandleErrorResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var statusCode = (int)response.StatusCode;
        var content = await response.Content.ReadAsStringAsync(cancellationToken);

        _logger.LogError(
            "Stax API returned error status {StatusCode}: {Content}",
            statusCode,
            content);

        throw response.StatusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized =>
                new UnauthorizedAccessException("Invalid or expired API key"),
            System.Net.HttpStatusCode.NotFound =>
                new KeyNotFoundException($"Resource not found: {response.RequestMessage?.RequestUri}"),
            System.Net.HttpStatusCode.TooManyRequests =>
                new InvalidOperationException("Rate limit exceeded"),
            System.Net.HttpStatusCode.BadRequest =>
                new ArgumentException($"Invalid request: {content}"),
            _ when statusCode >= 500 =>
                new HttpRequestException($"Stax API server error ({statusCode}): {content}"),
            _ =>
                new HttpRequestException($"Stax API request failed ({statusCode}): {content}")
        };
    }
}
