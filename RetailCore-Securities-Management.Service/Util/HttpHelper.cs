using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Json;
using System.Text;

namespace RetailCore_Securities_Management.Service.Util
{
    [ExcludeFromCodeCoverage]
    public class HttpHelper : IHttpHelper
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly Serilog.ILogger _logger;
        private readonly IConfiguration _configuration;
        public HttpHelper(IHttpClientFactory httpClientFactory, Serilog.ILogger logger, IConfiguration configuration)
        {
            _httpClientFactory = httpClientFactory;

            _logger = logger;
            _configuration = configuration;
        }
        public async Task<(bool status, string message, T? data)> PostData<T>(object model, string url, string token)
        {
            try
            {
                var _client = _httpClientFactory.CreateClient();

                if (_client.DefaultRequestHeaders.Authorization == null && !string.IsNullOrWhiteSpace(token))
                {
                    token = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                       ? token : $"Bearer {token}";
                    _client.DefaultRequestHeaders.Add("Authorization", $"{token}");
                }

                var payload = JsonConvert.SerializeObject(model);
                var serverresponse = await _client.PostAsync(url, new StringContent(JsonConvert.SerializeObject(model), Encoding.UTF8, "application/json"));
                // var serverresponse = await _client.PostAsJsonAsync(url, model);
                var datastring = await serverresponse.Content.ReadAsStringAsync();

                _logger.Information("path: {path}, payload: {payload}, response:{response}", url, JsonConvert.SerializeObject(model), datastring);

                if (serverresponse.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    throw new ValidationException("You are not authorised");

                if (serverresponse.StatusCode == System.Net.HttpStatusCode.NotFound)
                    throw new ValidationException("Could not locate endpoint");

                if (serverresponse.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    return (false, "Invalid Data", default);
                }

                if (serverresponse.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                {
                    return (false, "Service returned an error", default);
                }

                if (serverresponse.StatusCode == System.Net.HttpStatusCode.OK || serverresponse.StatusCode == System.Net.HttpStatusCode.Created)
                {
                    var data = JsonConvert.DeserializeObject<T>(datastring, new JsonSerializerSettings()
                    {
                        ContractResolver = new CamelCasePropertyNamesContractResolver(),
                        DateTimeZoneHandling = DateTimeZoneHandling.Utc,
                        NullValueHandling = NullValueHandling.Ignore,
                        Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()) },
                        Error = (sender, args) => args.ErrorContext.Handled = true

                    }) ?? default;
                    return (true, "Success", data!);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex.Message, ex);
                _logger.Error(ex, "Error: path: {path}, payload: {@payload}", url, JsonConvert.SerializeObject(model));
                throw new ValidationException(ex?.Message ?? ex.InnerException?.Message ?? "An unexpected error occured");
            }

            throw new ValidationException("Remote server returned an error");
        }
        public async Task<string> Post(string payload, string url, string type, string token)
        {
            var _client = _httpClientFactory.CreateClient();
            if (_client.DefaultRequestHeaders.Authorization == null)
                _client.DefaultRequestHeaders.Add("Authorization", $"{token}");

            var request = new StringContent(payload, Encoding.Default, type);

            var response = await _client.PostAsync(url, request);
            var responsestring = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                _logger.Error(responsestring);


            return responsestring;
        }
        public async Task<T?> GetData<T>(string url, string token, string? methodName)
        {
            var _client = _httpClientFactory.CreateClient();
            if (_client.DefaultRequestHeaders.Authorization == null)
            {
                if (!token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    token = $"Bearer {token}";
                }
                _client.DefaultRequestHeaders.Add("Authorization", $"{token}");
            }
            var response = await _client.GetAsync(url);
            var datastring = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.Information("path: {Url}, response:{Response}", url, datastring);
            }

            _logger.Information($"Url: {url},  {methodName} Response: {datastring}");


            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                throw new UnauthorizedAccessException("Unauthorized, invalid or expired token");

            if (response.StatusCode != System.Net.HttpStatusCode.OK)
                throw new ValidationException("No matching record found");

            var data = JsonConvert.DeserializeObject<T>(datastring, new JsonSerializerSettings()
            {
                Error = (sender, error) => error.ErrorContext.Handled = true

            }) ?? default;


            return data;
        }

        public async Task<T?> GetDatawithkey<T>(string url, string token, string apikey)
        {
            var _client = _httpClientFactory.CreateClient();

            if (_client.DefaultRequestHeaders.Authorization is not null)
            {
                _logger.Information("Authorization Header is not null");
            }

            if (_client.DefaultRequestHeaders.Authorization is null && token is not null)
                _client.DefaultRequestHeaders.Add("Authorization", $"{token}");


            if (!_client.DefaultRequestHeaders.Contains("X-S2S-API-KEY") && !string.IsNullOrEmpty(apikey))
                _client.DefaultRequestHeaders.Add("X-S2S-API-KEY", $"{apikey}");


            var response = await _client.GetAsync(url);
            var datastring = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.Information("path: {Url}, response:{Response}", url, datastring);
            }

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                _logger.Warning("path: {path}, token: {token}, response:{response}", url, token, datastring);

                throw new UnauthorizedAccessException("invalid or expired token");
            }

            if (response.StatusCode != System.Net.HttpStatusCode.OK)
                throw new ValidationException("No matching record found");

            var data = JsonConvert.DeserializeObject<T>(datastring, new JsonSerializerSettings()
            {
                Error = (sender, error) => error.ErrorContext.Handled = true

            }) ?? default;

            return data;
        }

        public async Task<string> Postwithkey(string payload, string url, string type, string apikey, bool journalPost = false)
        {
            var _client = _httpClientFactory.CreateClient();
            if (!_client.DefaultRequestHeaders.Contains("X-S2S-API-KEY"))
                _client.DefaultRequestHeaders.Add("X-S2S-API-KEY", $"{apikey}");

            if (journalPost)
            {
                if (!_client.DefaultRequestHeaders.Contains("API_KEY"))
                    _client.DefaultRequestHeaders.Add("API_KEY", $"{_configuration.GetSection("Journal_Post_Api_Key").Value}");
                // _client.DefaultRequestHeaders.Add("API_KEY", $"{Environment.GetEnvironmentVariable(EnvNames.Journal_Post_Api_Id)}");

                if (!_client.DefaultRequestHeaders.Contains("APP_ID"))
                    _client.DefaultRequestHeaders.Add("APP_ID", $"{_configuration.GetSection("Journal_Post_Api_Key").Value}");
            }

            var request = new StringContent(payload, Encoding.Default, type);

            var response = await _client.PostAsync(url, request);
            var responsestring = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                _logger.Error(responsestring);


            return responsestring;
        }

        public async Task<(bool status, string message, T data)> PostDatawithkey<T>(object model, string url, string token, string apikey, bool journalPost)
        {
            var msg = "";
            try
            {
                var _client = _httpClientFactory.CreateClient();
                //  _client.Timeout = TimeSpan.FromMicroseconds(1);

                if (_client.DefaultRequestHeaders.Authorization == null && token is not null)
                    _client.DefaultRequestHeaders.Add("Authorization", $"{token}");


                if (!_client.DefaultRequestHeaders.Contains("X-S2S-API-KEY"))
                    _client.DefaultRequestHeaders.Add("X-S2S-API-KEY", $"{apikey}");

                if (journalPost)
                {
                    if (!_client.DefaultRequestHeaders.Contains("API_KEY"))
                        _client.DefaultRequestHeaders.Add("API_KEY", $"{_configuration.GetSection("Journal_Post_Api_Key").Value ?? "ed690c09-e1a1-4c79-af3f-a51bad342bcf"}");

                    if (!_client.DefaultRequestHeaders.Contains("APP_ID"))
                        _client.DefaultRequestHeaders.Add("APP_ID", $"{_configuration.GetSection("Journal_Post_App_Id").Value ?? "INVESTMENT_003"}");
                    //_client.DefaultRequestHeaders.Add("APP_ID", $"{Environment.GetEnvironmentVariable(EnvNames.Journal_Post_Api_Id) ?? "INVESTMENT_003"}");

                }


                var response = await _client.PostAsJsonAsync(url, model);
                var datastring = await response.Content.ReadAsStringAsync();
                msg = datastring;

                var mod = JsonConvert.SerializeObject(model);
                _logger.Information("path: {path}, payload: {payload}, response:{response}, Key:{key}, token: {token}", url, JsonConvert.SerializeObject(model), datastring, apikey, token);

                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                {
                    _logger.Warning("Unauthorized, path: {Path}, payload: {@Payload}, response:{Pesponse}", url, model, datastring);
                    return (false, "You are not authorised. (ERROR401)", default);

                }

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return (false, $"Cound not locate endpoint {url} ", default);

                }

                if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    _logger.Warning("path: {Path}, payload: {@Payload}, response:{Response}", url, model, datastring);
                    return (false, "Invalid Data", default);
                }


                if (response.StatusCode == System.Net.HttpStatusCode.InternalServerError && journalPost == true)
                {
                    var data = JsonConvert.DeserializeObject<T>(datastring, new JsonSerializerSettings()
                    {
                        Error = (sender, error) => error.ErrorContext.Handled = true

                    }) ?? default;
                    return (true, "Success", data!);
                }

                if (response.StatusCode == System.Net.HttpStatusCode.OK || response.StatusCode == System.Net.HttpStatusCode.Created)
                {
                    var data = JsonConvert.DeserializeObject<T>(datastring, new JsonSerializerSettings()
                    {
                        Error = (sender, error) => error.ErrorContext.Handled = true

                    }) ?? default;
                    return (true, "Success", data!);
                }
            }
            //catch (Exception ex)
            //{
            //    _logger.LogError(ex, "Error: path: {path}, payload: {payload}", url,JsonConvert.SerializeObject(model));
            //    return (false, ex.Message, default); 

            //}

            catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
            {
                _logger.Error(ex, "Error: path: {Path}, payload: {@Payload}", url, JsonConvert.SerializeObject(model));
                return (false, ex.Message, default);
            }
            catch (HttpRequestException ex)
            {
                _logger.Error(ex, "Error: path: {Path}, payload: {@Payload}", url, model);
                return (false, ex.Message, default);
            }



            throw new ValidationException($"Remote server returned an error {msg}");
        }


    }
}
