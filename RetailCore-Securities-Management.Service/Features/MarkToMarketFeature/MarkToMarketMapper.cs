using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature
{
    public static class MarkToMarketMapper
    {
        public static MarkToMarketInstrument MapToBooking(this MarkToMarketInstrument booking, MarkToMarketModel model, SecurityBooking realBooking)
        {
            if (booking == null)
            {
                throw new ArgumentNullException("MTM Instrument cannot be null");
            }

            booking.InstrumentName = model.InstrumentName;
            booking.RevaluationDate = model.RevaluationDate;
            booking.PreviousPrice = realBooking?.Price;
            booking.NewPrice = model.NewPrice;
            booking.ClosingRate = model.ClosingRate;
            booking.PreviousYield = realBooking?.Yield;
            booking.NewYield = model.NewYield;
            booking.NewRate = model.NewRate;
            booking.MtmAdjustmentAmount = model.MtmAdjustmentAmount;
            booking.ProductType = model.ProductType;
            booking.IsActive = model.IsActive;
            //booking.MarkToMarketRequestId = model.MarkToMarketRequestId.Value;

            return booking;
        }


        public static void RequestMapping(MarkToMarketSecuritiesModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, MarkToMarketRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.BatchId = model.BatchId ?? request.BatchId ?? Guid.NewGuid();
            model.BatchId = request.BatchId;
            request.MetaInfo = JsonSerializer.Serialize<MarkToMarketSecuritiesModel>(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.Request = actiontype;
            request.Department = user.Department;
            request.InstrumentsCount = model.markToMarketModel.Count();
            request.Comment = model.Comment;
            request.ProductType = model.ProductType;
        }

        public static void RequestApprovalMapping(AppUser user, MarkToMarketRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Created_By_Branch = user.Branch;
            request.ApprovedOn = DateTime.UtcNow;

            request.LastComment = $"Approved";
        }
    }
}
