using Azure.Core;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Migrations;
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
        private readonly IGenericRepository<SecurityBooking> _securityRepo;
        private readonly IGenericRepository<Product> _productRepo;

        public CorpRedemptionService(IGenericRepository<SecurityBooking> securityRepo, IGenericRepository<Product> productRepo)
        {
            _securityRepo = securityRepo;
            _productRepo = productRepo;
        }

        public async Task<PagedResponse<IReadOnlyList<CorpRedemptionModel>>> GetAll(GetCorpRedemptionFilter filter, AppUser user)
        {
            var Security = await _securityRepo.GetAllQueryable(null, null, null);
            var Product = await _productRepo.GetAllQueryable(null, null, null);

            Security = Security.OrderByDescending(c => c.Updated_At).AsQueryable();

            Security = Security.Where(c => c.Position > 0);

            if (!string.IsNullOrEmpty(filter.Search))
            {
                Security = Security.Where(c => c.Issuer.ToLower().Trim() == filter.Search.ToLower().Trim());
            }


            if (filter.Start_Date is not null)
                Security = Security.Where(c => c.MaturityDate >= filter.Start_Date);

            if (filter.End_Date is not null)
                Security = Security.Where(c => c.MaturityDate <= filter.End_Date);

            var query = from sb in Security
                        join p in Product on sb.ProductId equals p.Id
                        select new CorpRedemptionModel
                        {
                            SecurityBookingId = sb.Id,
                            RedemptionApprovalStatus = sb.RedemptionApprovalStatus,
                            Position = sb.Position,
                            WithHoldingTax = sb.WithHoldingTax,
                            MaturityDate = sb.MaturityDate,
                            RedemptionAmount = sb.RedemptionAmount,
                            Description = p.Description,
                            Currency = p.Currency,
                            Issuer = p.Issuer,
                            Security = sb.SecurityName,
                            //CouponRate = p.CouponRate,
                            RedemptionDate = sb.MaturityDate,
                            DayCountBasis = p.CountBasis
                        };


            var count = query.Count();

            var pagedResult = query.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<CorpRedemptionModel>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetCorporateRedemptionStats(DateOnly maturedate, AppUser user)
        {
            var records = await _securityRepo.GetAllQueryable(c => c.MaturityDate == maturedate , null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();


            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<AppResponse<bool>> Approve(Guid corpId, AppUser user)
        {
            var record = await _securityRepo.GetBy(c => c.Id == corpId );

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

            await _securityRepo.UpdateAsync(record);

            return new AppResponse<bool>(true, "Corporate Redemption approved", null);
        }

        public async Task<AppResponse<bool>> Reject(Guid corpId, AppUser user, RejectRequestModel model)
        {

            var rejectrecord = await _securityRepo.GetByIdAsync(corpId);

            if (rejectrecord is null)
                throw new ValidationException("Request not found");


            if (rejectrecord.RedemptionApprovalStatus == RedemptionApprovalStatus.Approved || rejectrecord.RedemptionApprovalStatus == RedemptionApprovalStatus.Pending)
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
            //rejectrecord.Reason = model.Reason;

            await _securityRepo.UpdateAsync(rejectrecord);


            return new AppResponse<bool>(true, $"Customer Portfolio {rejectrecord.RedemptionApprovalStatus.ToString()} rejected", null);
        }

    }
}
