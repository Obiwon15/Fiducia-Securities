using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Util;

namespace RetailCore_Securities_Management.Service.Features.LoginFeature
{
    public class LoginService : ILoginService
    {
        private readonly IHttpHelper _htppHelper;
        private readonly IConfiguration _configuration;
        public LoginService(IHttpHelper httpHelper, IConfiguration configuration)
        {
            _htppHelper = httpHelper;
            _configuration = configuration;
        }
        public async Task<LoginResponse> SystemUserLogin()
        {
            var baseUrl = EnvNames.Get(EnvNames.AuthUrl, _configuration);
            var model = new LoginModel
            {
                email = EnvNames.Get(EnvNames.EodUser, _configuration, "admin@peerless.com"),
                password = EnvNames.Get(EnvNames.EodPassword, _configuration)
            };

            // Previous implementation read exclusively from environment variables,
            // which broke local dev (variables not set). Replaced with EnvNames.Get()
            // which falls back to IConfiguration (appsettings.json) when the env var is absent.
            // #if (DEBUG)
            //     var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            //     LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@peerless.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };
            // #elif (RELEASE)
            //     LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@appquest.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };
            //     var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            // #endif

            var url = $"{baseUrl}/api/v1/auth/login/";
            try
            {
                var data = await _htppHelper.PostData<LoginResponse>(model, url, null);
                if (!data.status)
                    throw new ValidationException($"Login failed for {model.email}, background processing aborted");
                return data.data;
            }
            catch (Exception ex)
            {
                throw new ValidationException($"Login failed for {model.email}, background processing aborted,{ex.Message ?? ex.InnerException?.Message}");
            }
        }

        public async Task<LoginResponse> SystemUserLogin(EocRequestModel requestModel)
        {
            var baseUrl = EnvNames.Get(EnvNames.AuthUrl, _configuration);
            var model = new LoginModel
            {
                email = EnvNames.Get(EnvNames.EodUser, _configuration, "admin@appquest.com"),
                password = EnvNames.Get(EnvNames.EodPassword, _configuration)
            };

            // Previous implementation read exclusively from environment variables,
            // which broke local dev (variables not set). Replaced with EnvNames.Get()
            // which falls back to IConfiguration (appsettings.json) when the env var is absent.
            // #if (DEBUG)
            //     var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            //     LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@appquest.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };
            // #elif (RELEASE)
            //     var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            //     LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@appquest.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };
            // #endif

            var url = $"{baseUrl}/api/v1/auth/login/";
            try
            {
                var data = await _htppHelper.PostData<LoginResponse>(model, url, null);
                if (!data.status)
                    throw new ValidationException($"Login failed for {model.email}, background processing aborted");
                //await PublishEocLogMaturity(requestModel, null, null, 0, false, true, logError, logError, "");
                return data.data;
            }
            catch (Exception ex)
            {
                throw new ValidationException($"Login failed for {model.email}, background processing aborted,{ex.Message ?? ex.InnerException?.Message}");
                //await PublishEocLogMaturity(requestModel, null, null, 0, false, true, logError, logError, "");
            }
        }
    }
}
