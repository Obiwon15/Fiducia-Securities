using RetailCore_Securities_Management.Domain.Models;

namespace Securities_Revaluation_Job.Services
{
    public interface IMarkToMarketProcessor 
    { 
        Task ProcessAsync(EocRequestModel model); 
    }
}
