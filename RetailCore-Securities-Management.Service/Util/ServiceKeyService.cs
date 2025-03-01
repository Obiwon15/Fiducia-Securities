using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

namespace RetailCore_Securities_Management.Service.Util
{
    [ExcludeFromCodeCoverage]
    public class ServiceKeyService : IServiceKey
    {
        private readonly IHttpHelper _httpHelper;
        private readonly IGenericRepository<ServiceKey> _repo;
        private readonly ILogger<ServiceKeyService> _logger;
        public ServiceKeyService(IHttpHelper httpHelper, IGenericRepository<ServiceKey> repo, ILogger<ServiceKeyService> logger)
        {
            _httpHelper = httpHelper;
            _repo = repo;
            _logger = logger;
        }

        public async Task<KeyResponse> GetSavedKey(string token, AppUser user, string transasctionmsg)
        {
            var records = await _repo.GetAllAsync();
            if (records.Count() == 0)
            {
                // if (user.Is_Super.ToLower() == "true")
                // {
                return await GetAndSaveKey(token, user);
                // }
                //else
                //{
                //    throw new ValidationException($"No service key saved, {transasctionmsg} Transaction should be processed by super admin");
                //}
            }
            else
            {
                var record = records.FirstOrDefault();
                if (record is null)
                    throw new ValidationException("No service key has been saved");


                if (user.Is_Super.ToLower() == "true")
                {
                    var data = await ValidateKey(new ValidatekeyModel() { api_key = record.Key }, token);
                    if (data is not null && data.success == false && user.Is_Super.ToLower() == "true")
                        return await GetAndUpdateKey(token, user, record);

                    if (data is null)
                    {
                        return await GetAndUpdateKey(token, user, record);
                    }

                    return new KeyResponse() { success = true, data = new() { key = record.Key } };
                }

                else
                {
                    return new KeyResponse() { success = true, data = new() { key = record.Key } };
                }
                throw new ValidationException($"No service key saved, {transasctionmsg} Transaction should be processed by super admin");
            }

        }


        public async Task<KeyResponse> GetSavedKeyOnly()
        {
            var records = await _repo.GetAllAsync();
            if (records.Count() == 0)
            {
                throw new ValidationException($"No service key found, contact admin");
            }
            else
            {
                var record = records.FirstOrDefault();
                if (record is null)
                    throw new ValidationException("No service key has been saved");

                return new KeyResponse() { success = true, data = new KeyData() { key = record.Key } };
            }
        }
        private async Task<KeyResponse> GetAndSaveKey(string token, AppUser user)
        {
            var response = await GetServieKey(token, user);
            ServiceKey serviceKey = new ServiceKey();
            serviceKey.Key = response.data.key;
            await _repo.AddAsync(serviceKey);
            return response;
        }

        private async Task<KeyResponse> GetAndUpdateKey(string token, AppUser user, ServiceKey serviceKey)
        {
            var response = await GetServieKey(token, user);
            serviceKey.Key = response.data.key;
            await _repo.UpdateAsync(serviceKey);
            return response;
        }



        public async Task<KeyResponse> GetServieKey(string token, AppUser user)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            var url = $"{baseUrl}/api/v1/service-auth/active-header-key/";
            var data = await _httpHelper.GetData<KeyResponse>(url, token,null);

            if (data.data is null)
            {
                data = await GenerateKey(token, user);
            }
            return data;
        }

        private async Task<KeyResponse> GenerateKey(string token, AppUser user)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            var url = $"{baseUrl}/api/v1/service-auth/generate-header-key/";
            var data = await _httpHelper.PostData<KeyResponse>(null, url, token);
            _logger.LogInformation($"Super admin {user.FullName} generating another key");
            return data.data;
        }

        private async Task<KeyResponse> ValidateKey(ValidatekeyModel model, string token)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
            var url = $"{baseUrl}/api/v1/service-auth/verify-header-key/";
            var data = await _httpHelper.PostData<KeyResponse>(model, url, token);

            return data.data ?? default;
        }

    }


    public class KeyResponse
    {
        public bool success { get; set; }
        public KeyData data { get; set; }
    }

    public class KeyData
    {
        public string key { get; set; }
    }



    public class ValidatekeyModel
    {
        public string api_key { get; set; }
    }


}
