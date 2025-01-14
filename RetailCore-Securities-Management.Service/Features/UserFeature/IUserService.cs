using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.UserFeature
{
    public interface IUserService
    {
        Task<UserInfoModel> GetUser(Guid userid, string token);
        Task<List<UserInfoModel>> GetUsers(UserListFilter filter, string token);

    }
}
