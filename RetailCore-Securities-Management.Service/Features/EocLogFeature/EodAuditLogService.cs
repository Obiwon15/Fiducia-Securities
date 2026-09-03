using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.EocLogFeature
{
    public class EodAuditLogService : IEodAuditLogService
    {
        private readonly IAuditLog _auditLogService;
        private readonly ILogger<EodAuditLogService> _logger;
        public EodAuditLogService(IAuditLog auditLogService, ILogger<EodAuditLogService> logger)
        {
            _auditLogService = auditLogService;
            _logger = logger;
        }

        public async Task AuditLogEODValues(string eodRunId, LogData eodLog, string reasonForFailure, string token)
        {
            try
            {
                var options = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
                string auditLogJson = System.Text.Json.JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
                {
                    eocRunInformation = eodRunId,
                    eodLog = eodLog,
                    reasonForFailure = reasonForFailure
                }, options);

                var currentUser = SetClaimsIdentity(token).Result;
                await _auditLogService.Add(currentUser, token, "SUCESS",
                                            "", "EOD", auditLogJson,
                                            null, AuditActivityType.EOD.ToString(), AuditEnvNames.EOCProcessing.MicroService,
                                            AuditEnvNames.EOCProcessing.ModuleId);
            }

            catch (Exception error)
            {
                _logger.LogError(error, error.Message ?? error.InnerException?.Message, "An internal error occurred, audit log failed to log EOD");
            }

        }
        private async Task<AppUser> SetClaimsIdentity(string token)
        {
            try
            {
                var tokenPayload = new TokenPayload() { token = token };

                DecodeTokenResponse tokenResponse = null;
                var url = $"{Environment.GetEnvironmentVariable(EnvNames.AuthUrl)}/api/v1/auth/decode/";

                tokenResponse = await PostData2(tokenPayload, $"{url}", token);
                if (tokenResponse == null)
                {
                    return null;
                }


                var loginTime = DateTime.UtcNow;

                var userRoles = JsonConvert.SerializeObject(tokenResponse.role_names);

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
                         new Claim(ClaimTypes.Email,tokenResponse.email),
                         new Claim(ClaimTypes.NameIdentifier,tokenResponse.id),
                         new Claim(ClaimTypes.MobilePhone,tokenResponse.phone),
                         new Claim("is_super", tokenResponse.is_superuser.ToString()),
                         new Claim(ClaimTypes.UserData, token),
                         new Claim("branch", tokenResponse.branch?? ""),
                         new Claim("login_time", loginTime.ToString()),
                         new Claim("tenant_id", tokenResponse.tenant_id),
                         new Claim("roles", userRoles),
                         new Claim("session_id", tokenResponse.session_id??""),
                         new Claim("branch_code", branchCode),
                         new Claim("branch_name", branchName),
                         new Claim("department",tokenResponse.department??"")

                     };

                var claimsIdentity = new ClaimsIdentity
                    (claims, "");
                var claimsPrincipal = new ClaimsPrincipal
                    (claimsIdentity);

                return new AppUser(claimsPrincipal);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.Message);
                return null;
            }
        }
        async Task<DecodeTokenResponse> PostData2(object model, string url, string key)
        {
            try
            {
                ServicePointManager.ServerCertificateValidationCallback += (sender, certificate, chain, sslPolicyErrors) => true;

                using (var client = new WebClient())
                {
                    client.Headers[HttpRequestHeader.ContentType] = "application/json";
                    client.Headers[HttpRequestHeader.Authorization] = key;

                    var jsonObj = JsonConvert.SerializeObject(model);
                    _logger.LogInformation($"jsonObj: {jsonObj}");

                    string responseString;

                    try
                    {
                        responseString = await client.UploadStringTaskAsync(url, jsonObj);
                    }
                    catch (WebException ex)
                    {
                        if (ex.Response is HttpWebResponse response)
                        {
                            _logger.LogInformation($"url {url} that was called for Log");
                            _logger.LogInformation($"response Log {response.StatusCode}");
                            var datastring = await new StreamReader(response.GetResponseStream()).ReadToEndAsync();
                            _logger.LogInformation($"datastring {datastring} Log");

                            if (response.StatusCode == HttpStatusCode.Unauthorized)
                                _logger.LogError("You are not authorized");

                            if (response.StatusCode == HttpStatusCode.NotFound)
                                _logger.LogError("Could not locate endpoint");

                            if (response.StatusCode == HttpStatusCode.BadRequest)
                            {
                                return null;
                            }
                            return null;
                        }
                        return null;
                    }

                    var data = JsonConvert.DeserializeObject<DecodeTokenResponse>(responseString, new JsonSerializerSettings
                    {
                        Error = (sender, error) => error.ErrorContext.Handled = true
                    }) ?? default;
                    return data;
                }
            }
            catch (Exception ex)
            {

                _logger.LogError(ex, ex.Message ?? ex.InnerException.Message ?? "Authservice error occured");
                _logger.LogError("Auth Service unavailable, try again");
            }
            _logger.LogError("Auth Service unavailable, try again");
            return null;
        }
        public class TokenPayload
        {
            public string token { get; set; }
        }
    }

}

