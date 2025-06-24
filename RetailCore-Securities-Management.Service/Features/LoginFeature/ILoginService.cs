using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.LoginFeature
{
    public interface ILoginService
    {
        Task<LoginResponse> SystemUserLogin();
        Task<LoginResponse> SystemUserLogin(EocRequestModel requestModel);
    }
}
