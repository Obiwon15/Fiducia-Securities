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
            request.BatchId ??= Guid.NewGuid();
            model.BatchId = request.BatchId;
            request.MetaInfo = JsonSerializer.Serialize<MarkToMarketSecuritiesModel>(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.Request = actiontype;
            request.Department = user.Department;
            request.InstrumentsCount = model.markToMarketModel.Count();
            request.Comment = model.Comment;
            request.ProductType = model.ProductType;
        }

        // Interest-bearing instruments must be MTM-eligible the moment the product goes live —
        // otherwise nobody can select it for pricing until someone happens to submit a price for
        // it first. Seed an already-approved MarkToMarketInstrument row at par (100) so the
        // instrument is immediately visible/selectable; its first real revaluation still comes
        // from a regular MTM submission.
        public static MarkToMarketInstrument SeedApprovedInterestBearingInstrument(Product product, AppUser user)
        {
            const decimal parPrice = 100m;
            return new MarkToMarketInstrument
            {
                InstrumentName = product.SecurityName,
                ProductType = product.ProductType,
                RevaluationDate = DateOnly.FromDateTime(DateTime.UtcNow),
                PreviousPrice = parPrice,
                NewPrice = parPrice,
                MtmAdjustmentAmount = 0,
                IsActive = true,
                Created_By = user.FullName,
                Created_By_Id = user.UserId,
                ApprovedOn = DateTime.UtcNow,
                Approved_By = user.FullName,
                Approved_By_Id = user.UserId,
                Approved_By_Branch_Id = user.BranchCode,
            };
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
