using RetailCore_Securities_Management.Domain.Models;

namespace Securities_Interest_Engine.Services
{
    public interface IInterestEngineService
    {
        Task ProcessAsync(EocRequestModel model);
    }
}
