using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Util
{
    public interface IServiceKey
    {
        Task<KeyResponse> GetSavedKey(string token, AppUser user, string transasctionmsg);
        Task<KeyResponse> GetServieKey(string token, AppUser user);

        Task<KeyResponse> GetSavedKeyOnly();

    }
}
