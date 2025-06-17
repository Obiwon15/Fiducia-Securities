
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Securities.Shared.infrastructure.Utilitites;

public class IHttpClientHelpers : IHttpClientHelper
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<IHttpClientHelpers> _logger;

    public IHttpClientHelpers(IHttpClientFactory httpClientFactory, ILogger<IHttpClientHelpers> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<HttpResponse<T>> Get<T>(string url, string? token = null, Dictionary<string, string>? headers = null)
        => await SendRequest<T>(HttpMethod.Get, url, null, token, headers);

    public async Task<HttpResponse<T>> Post<T>(string url, object content, string? token = null, Dictionary<string, string>? headers = null)
        => await SendRequest<T>(HttpMethod.Post, url, content, token, headers);

    private async Task<HttpResponse<T>> SendRequest<T>(HttpMethod method, string url, object? content = null, string? token = null, Dictionary<string, string>? headers = null, CancellationToken cancellationToken = default)
    {
        using var client = CreateHttpClient(token);
        using var request = new HttpRequestMessage(method, url);

        if (headers is not null)
        {
            foreach (var header in headers)
            {
                request.Headers.Add(header.Key, header.Value);
            }
        }

        if (content is not null && (method == HttpMethod.Post || method == HttpMethod.Put || method == HttpMethod.Patch))
        {
            request.Content = JsonContent.Create(content);
        }

        try
        {
            _logger.LogDebug("Sending {Method} request to {Url}", method, url);

            using var response = await client.SendAsync(request, cancellationToken);
            var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);

            _logger.LogDebug("Received response from {Url} - Status: {StatusCode}", url, response.StatusCode);

            if (!response.IsSuccessStatusCode)
            {
                var errorMessage = $"Request failed: {url} - Status: {response.StatusCode}";
                _logger.LogWarning("Request failed: {Url} - Status: {StatusCode}", url, response.StatusCode);

                return HttpResponse<T>.Failure(errorMessage);
            }

            var data = JsonConvert.DeserializeObject<T>(responseContent, 
                new JsonSerializerSettings()
                    {
                        ContractResolver = new CamelCasePropertyNamesContractResolver(),
                        DateTimeZoneHandling = DateTimeZoneHandling.Utc,
                        NullValueHandling = NullValueHandling.Ignore,
                        Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()) },
                        Error = (sender, args) => args.ErrorContext.Handled = true
                    });
            return HttpResponse<T>.Success(data);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "HTTP request failed to {Url}", url);
            return HttpResponse<T>.Failure("Network communication error");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error calling {Url}", url);
            return HttpResponse<T>.Failure("An unexpected error occurred");
        }
    }

    private HttpClient CreateHttpClient(string? token)
    {
        var client = _httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(token))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return client;
    }
}


public record HttpResponse<T>
{
    public bool IsSuccess { get; init; }
    public T? Data { get; init; }
    public string? ErrorMessage { get; init; }

    public static HttpResponse<T> Success(T? data)
        => new() { IsSuccess = true, Data = data};

    public static HttpResponse<T> Failure(string errorMessage)
        => new() { IsSuccess = false, ErrorMessage = errorMessage };
}