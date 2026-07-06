using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public interface IAccountEntry
    {
        Task AdditionalPurchase(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc);
        Task LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc);
        Task LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, SecurityBooking securityBooking);
        Task OverBuyingTopUp(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, SecurityTransaction st, decimal mtmAdjustment, string token);
        Task OverSell(Guid bookingId, Guid requestId, SecurityTransaction st, AppUser user, string token);
        Task ShortBuy(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, SecurityTransaction st, decimal mtmAdjustment, string token);
        Task ShortSale(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token, CalcInvestmentBondResponse calc);
        Task FVPL_AdditionalBuy(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, SecurityTransaction st, string token, CalcInvestmentBondResponse calc);

        #region FVOCI
        Task Fvoci_AdditionalBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc);
        Task Fvoci_LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc);
        Task Fvoci_OverBuyingTopUp(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_ShortplusBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, SecurityBooking securityBooking);
        Task Fvoci_ShortSale(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token, CalcInvestmentBondResponse calc);
        Task Fvoci_OverSell(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token);
        #endregion

        #region Coupon
        Task Corporate_CouponPay(Guid bookingId, AppUser user, decimal amount, string token);
        #endregion

        #region Armotised
        Task Amortised_Buy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc );
        Task Amortised_AdditionalBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc);
        Task Amortised_LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, SecurityBooking existingPosition = null);
        Task Customer_CouponPay(Guid bookingId, List<CustomerCouponPaymentList> paymentlist, AppUser user, string token);
        #endregion

        #region Solo Trade
        Task DebitAccount(string accountNumber, decimal amount, string narration, string currency = "NGN");
        Task CreditAccount(string accountNumber, decimal amount, string narration, string currency = "NGN");
        Task<SoloTradeJournalDetails> HandleSoloTradeAccounting(CustomerPortfolio customer, string customerAccountNumber, string bankInternalAccount, string bankCommissionAccount, string bankFmdqAccount, decimal consideration, decimal commission, decimal fmdqCharge, TradeDirection tradeDirection, string securityName, bool isInterestBearing, string transactionReference, AppUser user, List<CustodyChargeObject> custodyCharges, string custodyChargeAccount, string secAndFmdqAccount, decimal secAndFmdqCharge, string currency = "NGN");
        #endregion

        #region TP Settlement
        Task DebitAccount2(string accountNumber, decimal amount, string narration, string currency = "NGN");
        Task CreditAccount2(string accountNumber, decimal amount, string narration, string currency = "NGN");
        Task<TPSTradeJournalDetails> HandleTPSettlementTradeAccounting(CustomerPortfolio customer, string customerAccountNumber, string bankInternalAccount, string bankCommissionAccount, string bankFmdqAccount, decimal consideration, decimal commission, decimal fmdqCharge, decimal secAndFmdqCharge, string secAndFmdqAccount, decimal buyConsideration, decimal sellConsideration, string securityName, bool isInterestBearing, string transactionReference, AppUser user, string groupIdentifier, string currency = "NGN");
        #endregion

        #region Customer Trade
        Task CustomerTrade_Buy(CustomerTradeGLMapping gl, PortfolioCategory portfolioCategory,
            Portfolio_Type_Category portfolioType, string customerAccountNo, string currency,
            decimal cleanValue, decimal accruedInterest, decimal dirtyValue,
            decimal faceValue, (decimal Premium, decimal Discount) premiumDiscount,
            string securityName, string tradeRef, SecurityTransaction st, AppUser user, string token);

        Task CustomerTrade_Sell(CustomerTradeGLMapping gl, PortfolioCategory portfolioCategory,
            Portfolio_Type_Category portfolioType, string customerAccountNo, string currency,
            decimal cleanValue, decimal accruedInterest, decimal dirtyValue,
            decimal proRata, decimal faceValue, (decimal Premium, decimal Discount) premiumDiscount,
            bool postRealisedGainLoss,
            string securityName, string tradeRef, SecurityTransaction st, AppUser user, string token);
        #endregion


        #region Treasury bills
        #region FVPL
        Task LongBuy_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task AdditionalPurchase_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task TopUp_TB(Guid bookingId, NewBookingModel model, AppUser user, SecurityTransaction transaction, string token);
        Task OverBuyingTopUp_TB(Guid bookingId, NewBookingModel model, AppUser user, SecurityTransaction transaction, string token);
        Task ShortBuy_TB(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, decimal cleanPrice, decimal faceValue, decimal mtmAdjustment, SecurityTransaction transaction, string token);

        Task LongplusSell_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, NewBookingModel model);
        Task ShortSale_TB(Guid bookingId, NewBookingModel model, AppUser user, SecurityTransaction transaction, string token);
        Task OverSell_TB(Guid bookingId, NewBookingModel model, AppUser user, SecurityTransaction transaction, string token);
        #endregion
        #region FVOCI
        Task Fvoci_LongBuy_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_AdditionalPurchase_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_ShortplusBuy_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_OverBuyingTopUp_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);

        Task Fvoci_LongplusSell_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token);
        Task Fvoci_ShortSale_TB(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token);
        Task Fvoci_OverSell_TB(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token);
        #endregion
        #endregion
    }
}