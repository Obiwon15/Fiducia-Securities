using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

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

        private IQueryable<SecurityBooking> ApplyListFilters(GetCorpRedemptionFilter filter, AppUser user, IQueryable<SecurityBooking> security)
        {
            security = security.Where(c => c.Position > 0);

            security = GenericFilters<SecurityBooking>.ApplyOwnerFilter(filter.Filter_by, user, security);

            if (!string.IsNullOrEmpty(filter.Search))
            {
                security = security.Where(c => c.Issuer.ToLower().Trim() == filter.Search.ToLower().Trim());
            }

            if (filter.MaturityDate is not null)
                security = security.Where(c => c.MaturityDate == filter.MaturityDate.Value);

            if (filter.Start_Date is not null)
                security = security.Where(c => c.MaturityDate >= filter.Start_Date);

            if (filter.End_Date is not null)
                security = security.Where(c => c.MaturityDate <= filter.End_Date);

            return security;
        }

        public async Task<PagedResponse<IReadOnlyList<CorpRedemptionModel>>> GetAll(GetCorpRedemptionFilter filter, AppUser user)
        {
            var security = await _securityRepo.GetAllQueryable(null, null, null);
            var product = await _productRepo.GetAllQueryable(null, null, null);

            security = security.OrderByDescending(c => c.Updated_At).AsQueryable();

            security = ApplyListFilters(filter, user, security);

            var query = (from sb in security
                         join p in product on sb.ProductId equals p.Id
                         select new CorpRedemptionModel
                         {
                             Id = sb.Id,
                             SecurityBookingId = sb.Id,
                             RedemptionApprovalStatus = sb.RedemptionApprovalStatus,
                             Position = sb.Position,
                             WithHoldingTax = sb.WithHoldingTax,
                             MaturityDate = sb.MaturityDate,
                             RedemptionAmount = sb.RedemptionAmount,
                             Description = p.Description,
                             //     Currency = p.Currency,
                             Issuer = sb.Issuer,
                             Security = sb.SecurityName,
                             //CouponRate = p.CouponRate,
                             RedemptionDate = sb.MaturityDate,
                             //  DayCountBasis = p.CountBasis
                             Portfolio_Type_Category = sb.Portfolio_Type_Category,
                         }).AsQueryable();


            var count = query.Count();
            var pagedResult = query.Paginate(filter.Page, filter.Page_Size).ToList();

            return new PagedResponse<IReadOnlyList<CorpRedemptionModel>>("Success", pagedResult, count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetCorporateRedemptionStats(GetCorpRedemptionFilter filter, AppUser user)
        {
            var records = await _securityRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<AppResponse<bool>> Approve(Guid corpId, AppUser user)
        {
            var record = await _securityRepo.GetBy(c => c.Id == corpId);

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

        public async Task<CorpRedemptionModel> GetDetails(Guid id)
        {
            var record = await _securityRepo.GetByIdAsync(id);
            if (record is null)
                throw new ValidationException("Request not found");

            var product = await _productRepo.GetByIdAsync(record.ProductId);
            if (product is null)
                throw new ValidationException("Product not found");

            var result = new CorpRedemptionModel
            {
                Id = record.Id,
                RedemptionApprovalStatus = record.RedemptionApprovalStatus,
                Position = record.Position,
                WithHoldingTax = record.WithHoldingTax,
                MaturityDate = record.MaturityDate,
                RedemptionAmount = record.RedemptionAmount,
                //  Description = record.Description,
                Issuer = record.Issuer,
                Security = record.SecurityName,
                RedemptionDate = record.MaturityDate,
                Portfolio_Type_Category = record.Portfolio_Type_Category,
                Currency = product.Currency,
                DayCountBasis = product.CountBasis,



            };
            return result;

        }
    }
}
