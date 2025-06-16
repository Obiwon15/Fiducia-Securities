namespace Securities.Shared.infrastructure.Utilitites;

public interface IHttpClientHelper
{
    Task<HttpResponse<T>> Get<T>(string url, string? token = null, Dictionary<string, string>? headers = null);
    Task<HttpResponse<T>> Post<T>(string url, object content, string? token = null, Dictionary<string, string>? headers = null);
}
