using Azure.Core;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.CorporateRedemption;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature
{
    public class CorpRedemptionService : ICorpRedemptionService
    {
        private readonly IGenericRepository<CorporateRedemption> _corpRedemption;

        public CorpRedemptionService(IGenericRepository<CorporateRedemption> corpRedemption)
        {
            _corpRedemption = corpRedemption;
        }

        public async Task<AppResponse<CorporateRedemption>> AddCorporateRedemption(CorpRedemptionModel model, AppUser user)
        {
            var corp = new CorporateRedemption
            {
                SecurityBookingId = model.SecurityBookingId,
                Issuer = model.Issuer,
                Description = model.Description,
                CouponRate = model.CouponRate,
                Currency = model.Currency,
                DayCountBasis = model.DayCountBasis,
                FaceValue = model.FaceValue,
                MaturityDate = model.MaturityDate,
                RedemptionAmount = model.RedemptionAmount,
                Position = model.Position,
                RedemptionApprovalStatus = model.RedemptionApprovalStatus,
                RedemptionDate = model.RedemptionDate,
                WithHoldingTax = model.WithHoldingTax,
                Security = model.Security,
                
            };

            var newRedemption = await _corpRedemption.AddAsync(corp);
            
            return new AppResponse<CorporateRedemption>(newRedemption, "Corporate Redemption returned successfully");
        }

        public async Task<AppResponse<bool>> EditCorporateRedemption(Guid corpId, CorpRedemptionModel model, AppUser user) 
        {
            var editCorp = await _corpRedemption.GetByIdAsync(corpId);
            if (editCorp == null) 
            {
                return new AppResponse<bool>(false, "Corporate Redemption Id does not exist");
            }

            editCorp.MaturityDate = model.MaturityDate;
            editCorp.RedemptionDate = model.RedemptionDate;
            editCorp.Issuer = model.Issuer;
            editCorp.Description = model.Description;
            editCorp.Currency = model.Currency;
            editCorp.WithHoldingTax = model.WithHoldingTax;
            editCorp.RedemptionAmount = model.RedemptionAmount;
            editCorp.Position = model.Position;

            await _corpRedemption.UpdateAsync(editCorp);

            return new AppResponse<bool>(true, "Corporate Redemption updated successfully");
        }

        public async Task<PagedResponse<IReadOnlyList<CorporateRedemption>>> GetAll(GetCorpRedemptionFilter filter, AppUser user) 
        {
            var records = await _corpRedemption.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = records.Where(c => c.Position > 0);

            if (!string.IsNullOrEmpty(filter.Search))
            {
                records = records.Where(c => c.Security.ToLower().Trim() == filter.Search.ToLower().Trim());
            }


            if (filter.Start_Date is not null)
                records = records.Where(c => c.MaturityDate >= filter.Start_Date);

            if (filter.End_Date is not null)
                records = records.Where(c => c.MaturityDate <= filter.End_Date);


            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);




            return new PagedResponse<IReadOnlyList<CorporateRedemption>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<CorporateRedemption>> GetDetails(Guid id)
        {
            var record = await _corpRedemption.GetBy(c => c.Id == id);
            if (record is null)
                throw new ValidationException("Record not found");



            return new AppResponse<CorporateRedemption>(record, "Corporate Redemption details returned successfully", null);

        }

        public async Task<AppResponse<object>> GetCorporateRedemptionStats( AppUser user)
        {
            var records = await _corpRedemption.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();


            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<AppResponse<bool>> Approve(Guid corpId, AppUser user)
        {
            var record = await _corpRedemption.GetByIdAsync(corpId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RedemptionApprovalStatus == RedemptionApprovalStatus.Approved || record.RedemptionApprovalStatus == RedemptionApprovalStatus.Rejected)
                throw new ValidationException($"This request has already been {record.RedemptionApprovalStatus}");

            var oldRecordValue = record;

            record.RedemptionApprovalStatus = RedemptionApprovalStatus.Approved;
            record.Approved_By = user.FullName;
            record.Approved_By_Id = user.UserId;
            record.Approved_By_BranchName = user.BranchName;
            record.Created_By_Branch = user.Branch;
            record.ApprovedOn = DateTime.UtcNow;
            record.Created_By_BranchName = user.BranchName;
            record.Created_At = DateTime.UtcNow;
            record.Created_By = user.FullName;
            record.Created_By_Id = user.UserId;
            record.Updated_At = DateTime.UtcNow;


            return new AppResponse<bool>(true, "Corporate Redemption approved", null);
        }

        public async Task<AppResponse<bool>> Reject(Guid corpId, AppUser user, RejectRequestModel model)
        {

            var rejectrecord = await _corpRedemption.GetByIdAsync(corpId);

            if (rejectrecord is null)
                throw new ValidationException("Request not found");


            if (rejectrecord.RedemptionApprovalStatus == RedemptionApprovalStatus.Approved|| rejectrecord.RedemptionApprovalStatus == RedemptionApprovalStatus.Pending)
                throw new ValidationException($"This request has already been {rejectrecord.RedemptionApprovalStatus}");

            var oldRejectRecord = rejectrecord;

            var rejectmsg = "";
            var routemsg = "";

            rejectrecord.RecentlyUpdatedMeta = model.RecentlyUpdatedMeta;
            rejectrecord.RecentlyUpdated = true;
            rejectrecord.RedemptionApprovalStatus = RedemptionApprovalStatus.Rejected;
            rejectrecord.Approved_By_Id = user.UserId;
            rejectrecord.Approved_By = user.FullName;
            rejectrecord.Approved_By_Branch_Id = user.Branch;
            rejectrecord.Updated_At = DateTime.UtcNow;
            rejectrecord.Reason = model.Reason;

            await _corpRedemption.UpdateAsync(rejectrecord);

           
            return new AppResponse<bool>(true, $"Customer Portfolio {rejectrecord.RedemptionApprovalStatus.ToString()} rejected", null);
        }

        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {

            var record = await _corpRedemption.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Record with id not found");

            if (record.RedemptionApprovalStatus == RedemptionApprovalStatus.Approved)
                throw new ValidationException("You cant delete a corporate Redemption that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _corpRedemption.UpdateAsync(record);


            return new AppResponse<bool>(true, "Record has been deleted", null);

        }
    }
}
