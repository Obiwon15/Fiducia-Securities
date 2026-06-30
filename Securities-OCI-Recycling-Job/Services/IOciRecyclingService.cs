using RetailCore_Securities_Management.Domain.Models;

namespace Securities_OCI_Recycling_Job.Services
{
    public interface IOciRecyclingService
    {
        Task ProcessAsync(EocRequestModel model);
    }
}
