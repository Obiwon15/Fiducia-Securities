using Azure.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Api.Exceptions;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using Serilog;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace RetailCore_Securities_Management.Api.Middlewares
{
    public class MyAuthenticationOptions :
     AuthenticationSchemeOptions
    {
        public const string DefaultScheme = "Bearer";
        public string TokenHeaderName { get; set; } = "Authorization";
    }

    public class MyAuthenticationHandler : AuthenticationHandler<MyAuthenticationOptions>
    {

        private readonly Serilog.ILogger _logger;
        private readonly IConfiguration _configuration;
        public MyAuthenticationHandler(IOptionsMonitor<MyAuthenticationOptions> options, ILoggerFactory loggerFactory, UrlEncoder encoder, ISystemClock clock, Serilog.ILogger logger, IConfiguration configuration)
     : base(options, loggerFactory, encoder, clock)
        {
            _logger = logger;
            _configuration = configuration;
        }

        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            //check header first
            if (!Request.Headers
                .ContainsKey(Options.TokenHeaderName))
            {
                return AuthenticateResult.Fail($"Missing header: {Options.TokenHeaderName}");
            }

            string beartokentoken = Request
                .Headers[Options.TokenHeaderName]!;
            var token = beartokentoken.Split(' ')[1];

            var tokenPayload = new TokenPayload() { token = token };

            DecodeTokenResponse tokenResponse = null;
            var url = $"{Environment.GetEnvironmentVariable(EnvNames.AuthUrl)?.Trim()}/api/v1/auth/decode/";
           // var url = _configuration.GetSection("AUTH_SERVICE_API_URL").Value;


            #if DEBUG
                       tokenResponse = DemoToken();

            #else

                       tokenResponse = await PostData2(tokenPayload, $"{url}", token);
            #endif
           // tokenResponse = await PostData2(tokenPayload, $"{url}", token);

            if (tokenResponse is null)
            {
                return AuthenticateResult
                    .Fail($"Invalid token.");
            }

            // Capture login time
            var loginTime = tokenResponse.last_login;
            // Serialize roles data
            var userRoles = JsonConvert.SerializeObject(tokenResponse.role_names);
            // Branch details
            string branchCode = "";
            string branchName = "";
            if (tokenResponse.branch_code != null)
            {
                string[] branchCodes = tokenResponse.branch_code.Cast<string>().ToArray();

                switch (branchCodes.Length)
                {
                    case 1:
                        branchCode = branchCodes[0];
                        branchName = branchCodes[0];
                        break;
                    case 2:
                        branchCode = branchCodes[0];
                        branchName = branchCodes[1];
                        break;
                    default:
                        break;
                }
            }

            var claims = new List<Claim>()
                     {
                         new Claim(ClaimTypes.Name, tokenResponse.firstname + " " + tokenResponse.lastname),
                         new Claim(ClaimTypes.Email,tokenResponse.email ?? ""),
                         new Claim(ClaimTypes.NameIdentifier,tokenResponse.id ?? ""),
                         new Claim(ClaimTypes.MobilePhone,tokenResponse.phone ?? ""),
                         new Claim("is_super", tokenResponse.is_superuser.ToString()),
                         new Claim(ClaimTypes.UserData, beartokentoken),
                         new Claim("branch", tokenResponse.branch?? ""),
                         new Claim("login_time", loginTime.ToString()),
                         new Claim("tenant_id", tokenResponse.tenant_id ?? ""),
                         new Claim("roles", userRoles),
                         new Claim("session_id", tokenResponse.session_id??""),
                         new Claim("branch_code", branchCode),
                         new Claim("branch_name", branchName),
                         new Claim("department",tokenResponse.department??"")
                     };

            var claimsIdentity = new ClaimsIdentity
                (claims, Scheme.Name);
            var claimsPrincipal = new ClaimsPrincipal
                (claimsIdentity);

            return AuthenticateResult.Success
                (new AuthenticationTicket(claimsPrincipal,
                Scheme.Name));
        }

        private async Task<DecodeTokenResponse?> PostData(object model, string url, string key)
        {
            try
            {
                var _client = new HttpClient();
                _client.DefaultRequestHeaders.Add("Authorization", key);

                var response = await _client.PostAsJsonAsync(url, model);
                var datastring = await response.Content.ReadAsStringAsync();

                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                {
                    Log.Error(datastring);
                    throw new UnauthorizedAccessException("You are not authorized");

                }

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    throw new ValidationException($"Could not locate endpoint for auth service");

                if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    return null;
                }
                if (response.StatusCode == System.Net.HttpStatusCode.GatewayTimeout)
                    throw new ValidationException($"Auth service unavailable, gateway time out");

                if (response.StatusCode == System.Net.HttpStatusCode.InternalServerError)
                    throw new ValidationException($"Cant decode token provided, service is failing");

                if (response.StatusCode == System.Net.HttpStatusCode.OK)
                {
                    var data = JsonConvert.DeserializeObject<DecodeTokenResponse>(datastring, new JsonSerializerSettings()
                    {
                        Error = (sender, error) => error.ErrorContext.Handled = true

                    }) ?? default;
                    return data;
                }
            }
            catch (PermissionException ex)
            {
                Log.Error(ex, "path: {@path}, payload: {@payload}", url, model);
                throw;
            }

            throw new UnauthorizedAccessException("Auth Service unavailable, try again");
        }

        async Task<DecodeTokenResponse> PostData2(object model, string url, string key)
        {
            try
            {
                // Disable SSL certificate validation
                ServicePointManager.ServerCertificateValidationCallback += (sender, certificate, chain, sslPolicyErrors) => true;

                using (var client = new WebClient())
                {
                    client.Headers[HttpRequestHeader.ContentType] = "application/json";
                    client.Headers[HttpRequestHeader.Authorization] = key;

                    var jsonObj = JsonConvert.SerializeObject(model);
                    //    _logger.LogInformation("AuthEndpoint: {AuthUrl}", url);
                    //    _logger.LogInformation($"login info jsonObj: {jsonObj}");

                    string responseString;

                    try
                    {
                        responseString = await client.UploadStringTaskAsync(url, jsonObj);
                    }
                    catch (WebException ex)
                    {
                        if (ex.Response is HttpWebResponse response)
                        {

                            _logger.Information($"response Log {response.StatusCode}");
                            var datastring = await new StreamReader(response.GetResponseStream()).ReadToEndAsync();

                            if (response.StatusCode != HttpStatusCode.OK)
                            {
                                _logger.Error($"loginresponse {datastring} Log");

                            }

                            if (response.StatusCode == HttpStatusCode.Unauthorized)
                                throw new UnauthorizedAccessException("You are not authorized");

                            if (response.StatusCode == HttpStatusCode.NotFound)
                                throw new ValidationException("Could not locate endpoint");

                            if (response.StatusCode == HttpStatusCode.GatewayTimeout)
                            {
                                _logger.Error(ex, "Gateway Time out occured while calling url {URL}", url);
                            }

                            if (response.StatusCode == HttpStatusCode.BadRequest)
                            {
                                return null;
                            }

                            throw;
                        }
                        throw;
                    }

                    var data = JsonConvert.DeserializeObject<DecodeTokenResponse>(responseString, new JsonSerializerSettings
                    {
                        Error = (sender, error) => error.ErrorContext.Handled = true
                    }) ?? default;
                    return data;
                }
            }
            catch (PermissionException ex)
            {

                Log.Error(ex, ex.Message ?? ex.InnerException.Message ?? "Authservice error occured");
                throw new UnauthorizedAccessException(ex.Message ?? ex.InnerException.Message ?? "Auth Service unavailable, try again");
            }

            throw new UnauthorizedAccessException("Auth Service unavailable, try again");
        }
        private async Task<DecodeTokenResponse?> PostData3(object model, string url, string key)
        {
            try
            {
                var jsonObject = JsonConvert.SerializeObject(model);
                _logger.Information($"payload: {jsonObject}");
                var _client = new HttpClient();// _httpClientFactory.CreateClient();
                _client.DefaultRequestHeaders.Add("Authorization", key);

                var response = await _client.PostAsJsonAsync(url, model);
                var datastring = await response.Content.ReadAsStringAsync();

                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    throw new UnauthorizedAccessException("You are not authorized");

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    throw new ValidationException("Could not locate endpoint");

                if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    return null;

                }


                if (response.StatusCode == System.Net.HttpStatusCode.OK)
                {
                    var data = JsonConvert.DeserializeObject<DecodeTokenResponse>(datastring, new JsonSerializerSettings()
                    {
                        Error = (sender, error) => error.ErrorContext.Handled = true

                    }) ?? default;
                    return data;
                }
            }
            catch (PermissionException ex)
            {
                //  _logger.Error(ex, "path: {path}, payload: {payload}", url, model);
                throw ex;
            }

            throw new UnauthorizedAccessException("Auth Service unavailable, try again");
        }
        private DecodeTokenResponse DemoToken()
        {
            return new DecodeTokenResponse()
            {
                firstname = "Demo",
                lastname = "admin",
                id = Guid.Empty.ToString(),
                phone = "080",
                email = "ojunix@hotmail.com",
                is_superuser = true,
                branch = "HQ",
                tenant_id = Guid.Empty.ToString(),
                roles = new string[] { "super user authorizer", "currency authorizer" },
                role_names = new string[] { "Investment Initiator", "Investment Mgt initiator", "Investment Product Initiator", "Investment Product creator" },
                branch_code = new string[] { "Y008" },
                last_login = DateTime.Now,
                session_id = Guid.Empty.ToString(),
                department = "TREASURY OPERATIONS"
            };
        }
    }
    public class TokenPayload
    {
        public string token { get; set; }
    }
}
