using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public static class BookingMapper
    {
        public static SecurityBooking MapToBooking(this SecurityBooking booking, NewBookingModel model)
        {
            if (booking == null)
            {
                throw new ArgumentNullException("booking cannot be null");
            }
            booking.ProductType = model.ProductType ?? ProductType.InterestBearing;
            booking.ProductId = model.ProductId ?? Guid.Empty;
            booking.BookingType = model.BookingType ?? BookingType.CouterParty;
            booking.Portfolio_Type_Category = model.Portfolio_Type_Category ?? Portfolio_Type_Category.NA;
            booking.Portfolio_Type_Sub_Category = model.Portfolio_Type_Sub_Category ?? Portfolio_Sub.NA;
            booking.TradeDate = model.TradeDate ?? DateOnly.FromDateTime(DateTime.Now);
         
            booking.Depository = model.Depository ?? "";
            booking.FaceValue = model.FaceValue.Value;
            booking.Position = model.FaceValue.Value;
            booking.Price = model.Price ?? 0;
            booking.Narration = model.Narration;
            booking.DiscountRate = model.DiscountRate ?? 0;
            booking.DiscountValue = model.DiscountValue ?? 0;
            booking.CustomerPortfolioId = model.CustomerPortfolioId;
            booking.SubAccountId = model.SubAccountId ?? Guid.Empty;
            booking.SubPortfolioId = model.SubPortfolioId;
            booking.CounterPartyId = model.CounterPartyId ?? "";
            booking.CounterPartyName = model.CounterPartyName ?? "";
            booking.BookingTransactionType = model.BookingTransactionType;
            booking.Tenor = model.Tenor ?? 0;
            booking.Rate = model.Rate ?? 0;
            booking.HoldingPeriod = model.HoldingPeriod ?? 0;
            booking.TakeCustodyCharge = model.TakeCustodyCharge;
            booking.CustodyChargeRate = model.CustodyChargeRate;
            booking.SecAndFMDQCharge = model.SecAndFMDQCharge;
            booking.SettlementStatus = model.ValueDate > DateOnly.FromDateTime(DateTime.Now.Date)
                                        ? SettlementStatus.UnSettled
                                        : SettlementStatus.Settled;
            booking.GroupIdentifier = model.GroupIdentifier;

            if (booking.TakeCustodyCharge)
            {
                booking.CustodyChargeMetaInfo = JsonSerializer.Serialize(model.CustodyChargeObjects);
            }

            if (model.BookingTransactionType != BookingTransactionType.Pledge)
            {
                booking.ValueDate = model.ValueDate.Value;
                booking.Consideration = model.Consideration ?? 0;
            }

            if (model.BookingTransactionType == BookingTransactionType.Sell && model.BookingType == BookingType.Customer)
            {
                booking.FMDQCharge = model.FMDQCharge ?? 0;
                booking.CustodyFee = model.CustodyFee ?? 0;
                booking.WithHoldingTax = model.WithHoldingTax ?? 0;
            }

            if(model.BookingTransactionType==BookingTransactionType.SoloTrade)
            {
                //booking.Commission = model.Commission.Value;
                //booking.FMDQCharge = model.FMDQCharge.Value;
                //booking.Consideration = model.Consideration.Value;
                booking.Commission = model.Commission ?? 0;
                booking.FMDQCharge = model.FMDQCharge ?? 0;
                booking.Consideration = model.Consideration ?? 0;
            }
            if (model.BookingTransactionType == BookingTransactionType.Settlement)
            {
                booking.BuyPrice = model.BuyPrice ?? 0;
                booking.SellPrice = model.SellPrice ?? 0;
                booking.BuyCounterParty = model.BuyCounterParty;
                booking.SellCounterParty = model.SellCounterParty;
                booking.SellConsideration = model.SellConsideration ?? 0;
                booking.BuyConsideration = model.BuyConsideration ?? 0;
                booking.Commission = model.Commission ?? 0;
                booking.FMDQCharge = model.FMDQCharge ?? 0;
                booking.Consideration = model.Consideration ?? 0;
                booking.BuyYield = model.BuyYield ?? 0;
                booking.SellYield = model.SellYield ?? 0;
                booking.NetSettlement = model.NetSettlement ?? 0;
                booking.BuyDiscountRate = model.BuyDiscountRate ?? 0;
                booking.SellDiscountRate = model.SellDiscountRate ?? 0;
            }

            return booking;
        }


        public static void RequestMapping(NewBookingModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, SecurityBookingRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<NewBookingModel>(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.Request = $"{ActionText(model.BookingTransactionType)} of {model.Issuer}";
            request.Department = user.Department;
            request.BookingTransactionType= model.BookingTransactionType;
            request.BuyConsideration = model.BuyConsideration ?? 0;
            request.SellConsideration = model.SellConsideration ?? 0;
            request.BuyCounterParty = model.BuyCounterParty;
            request.SellCounterParty = model.SellCounterParty;
            request.BuyPrice = model.BuyPrice ?? 0;
            request.SellPrice = model.SellPrice ?? 0;
            request.BuyYield = model.BuyYield ?? 0;
            request.SellYield = model.SellYield ?? 0;
            request.NetSettlement = model.NetSettlement ?? 0;
            request.Tenor = model.Tenor ?? 0;
            request.Rate = model.Rate ?? 0;
            request.HoldingPeriod = model.HoldingPeriod ?? 0;
            request.BulkUploadId = model.BulkUploadId;
            request.CustodyChargeRate = model.CustodyChargeRate;
            request.TakeCustodyCharge = model.TakeCustodyCharge;

            // Persist the selected account number directly on the request so the authorizer
            // can review it without deserialising MetaInfo.
            request.CustomerAccountNumber = model.CustomerAccountNo;

            if (request.TakeCustodyCharge)
            {
                request.CustodyChargeMetaInfo = JsonSerializer.Serialize(model.CustodyChargeObjects, options);
            }
        }

        private static string ActionText(BookingTransactionType bookingTransactionType)
        {
            return bookingTransactionType switch
            {
                BookingTransactionType.Buy => "Purchase",
                BookingTransactionType.Sell => "Sales",
                BookingTransactionType.Pledge => "Nominate Pledge",
                _ => "Creation"
            };
        }

        public static void RequestApprovalMapping(AppUser user, SecurityBookingRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Approved_By_Branch_Id = user.Branch;
            request.ApprovedOn = DateTime.UtcNow;

            request.LastComment = $"{ActionText(request.BookingTransactionType)}  Approved";
        }

    }
}
