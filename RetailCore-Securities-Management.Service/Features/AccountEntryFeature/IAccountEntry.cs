using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public interface IAccountEntry
    {
        Task AdditionalPurchase(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task LongBuy(Guid bookingId, Guid requestId, AppUser user, string token);
        Task LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task OverBuyingTopUp(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, decimal faceValue, decimal price, decimal mtmAdjustment, string token);
        Task OverSell(Guid bookingId, Guid requestId, decimal faceValue, decimal consideration, decimal price, decimal mtmAdjustment, AppUser user, string token);
        Task ShortBuy(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, decimal cleanPrice, decimal faceValue, decimal mtmAdjustment, string token);
        Task ShortSale(Guid bookingId, Guid requestId, decimal faceValue, decimal consideration, decimal price, AppUser user, string token);
        Task TopUp(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, decimal faceValue, decimal price, string token);


        #region FVOCI
        Task Fvoci_AdditionalPurchase(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_OverBuyingTopUp(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_ShortplusBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_ShortSale(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token);
        Task Fvoci_OverSell(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token);


        #endregion

        #region Coupon

        Task Corporate_CouponPay(Guid bookingId, AppUser user, decimal amount, string token);
        #endregion



        #region Armotised
        Task Amortised_Buy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Customer_CouponPay(Guid bookingId, List<CustomerCouponPaymentList> paymentlist, AppUser user, string token);



        #endregion


        Task LongBuy_TB(Guid bookingId, Guid requestId, AppUser user, string token);

    }
}