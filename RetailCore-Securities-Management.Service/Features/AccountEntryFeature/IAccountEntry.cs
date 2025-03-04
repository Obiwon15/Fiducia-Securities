using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public interface IAccountEntry
    {
        Task LongBuy(Guid bookingId, Guid requestId, AppUser user, string token);
        Task TopUp(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, decimal faceValue, decimal price, string token);
    }
}