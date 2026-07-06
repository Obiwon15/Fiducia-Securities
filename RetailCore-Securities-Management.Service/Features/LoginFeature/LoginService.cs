using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Rendering;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Util;

namespace RetailCore_Securities_Management.Service.Features.LoginFeature
{
    public class LoginService : ILoginService
    {
        private readonly IHttpHelper _htppHelper;
        public LoginService(IHttpHelper httpHelper)
        {
                _htppHelper = httpHelper;
        }
        public async Task<LoginResponse> SystemUserLogin()
        {
            
            //LoginModel model = new() { email = "admin@appquest.com", password = "Password@@1" };
            //var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            //var baseUrl = "https://dev-retailcore-auth-api.sterling.ng";
#if (DEBUG)
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
           LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@peerless.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };
            //LoginModel model = new() { email = "admin@appquest.com", password = "Password@@1" };
            //var baseUrl = "https://dev-retailcore-auth-api.sterling.ng";

#elif (RELEASE)
           LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@appquest.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };
           var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);                      

#endif

            
            var url = $"{baseUrl}/api/v1/auth/login/";
            try
            {
                var data = await _htppHelper.PostData<LoginResponse>(model, url, null);
                if (!data.status)
                {
                    var logError = $"Login failed for {model.email}, background processing aborted";

                    throw new ValidationException(logError);
                }
                return data.data;
            }
            catch (Exception ex)
            {
                var logError = $"Login failed for {model.email}, background processing aborted,{ex.Message ?? ex.InnerException?.Message}";
                throw new ValidationException(logError);
            }
        }
        public async Task<LoginResponse> SystemUserLogin(EocRequestModel requestModel)
        {
            //LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@appquest.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };
#if (DEBUG)
            //var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            //LoginModel model = new() { email = "admin@appquest.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@appquest.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };

#elif (RELEASE)
           var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
                       LoginModel model = new() { email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@appquest.com", password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) };

#endif


            var url = $"{baseUrl}/api/v1/auth/login/";
            try
            {
                var data = await _htppHelper.PostData<LoginResponse>(model, url, null);
                if (!data.status)
                {
                    var logError = $"Login failed for {model.email}, background processing aborted";
                    //await PublishEocLogMaturity(requestModel, null, null, 0, false, true, logError, logError, "");

                    throw new ValidationException(logError);
                }
                return data.data;
            }
            catch (Exception ex)
            {
                var logError = $"Login failed for {model.email}, background processing aborted,{ex.Message ?? ex.InnerException?.Message}";
                //await PublishEocLogMaturity(requestModel, null, null, 0, false, true, logError, logError, "");
                throw new ValidationException(logError);
            }

        }
    }
}
