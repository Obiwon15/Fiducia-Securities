using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.UserFeature
{
    public class UserServices : IUserService
    {
        private readonly Serilog.ILogger _logger;
        private readonly IHttpHelper _client;
        private readonly IMemoryCache _memoryCache;
        private readonly IConfiguration _configuration;

        public UserServices(Serilog.ILogger logger, IHttpHelper httpClientFactory, IMemoryCache memoryCache, IConfiguration configuration)
        {
            _logger = logger;
            _client = httpClientFactory;
            _memoryCache = memoryCache;
            _configuration = configuration;
        }


        public async Task<UserInfoModel> GetUser(Guid userid, string token)
        {
            ///TODO: Cache this response too 
            UserInfoModel userModel;
            var cacheKey = $"User-{userid}";

            if (!_memoryCache.TryGetValue(cacheKey, out userModel))
            {
                var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
               // var baseUrl = _configuration.GetSection("AUTH_SERVICE_API_URL").Value;
                var url = $"{baseUrl}/api/v1/users/{userid}/";
                userModel = await _client.GetData<UserInfoModel>(url, token, "");
                _memoryCache.Set(cacheKey, userModel, TimeSpan.FromMinutes(1));
            }

            return userModel;

        }

        public async Task<List<UserInfoModel>> GetUsers(UserListFilter filter, string token)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
           // var baseUrl = _configuration.GetSection("AUTH_SERVICE_API_URL").Value;
            var url = $"{baseUrl}/api/v1/users/fetch/by-permission/?permissions={filter.permission}&search={filter.Search}";

            var data = await _client.GetData<UsersListModel>(url, token, "Get Users");

            return data.data;

        }


    }
}
