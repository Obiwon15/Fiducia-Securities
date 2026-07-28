using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures.Model;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures
{
    public class CorporateCouponService : ICorporateCouponService
    {

        private readonly IGenericRepository<CorporateCoupon> _corporateCouponRepo;
        //private readonly IGenericRepository<CorporateCouponView> _corporateCouponViewRepo;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;
        private readonly IGenericRepository<CouponSchedule> _couponScheduleRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IAccountEntry _accountEntry;

        public CorporateCouponService(IGenericRepository<CorporateCoupon> corporateCouponRepo, IGenericRepository<SecurityBooking> securityBookingRepo, IGenericRepository<CouponSchedule> couponScheduleRepo, IGenericRepository<Product> productRepo, IAccountEntry accountEntry)
        {
            _corporateCouponRepo = corporateCouponRepo;
            _securityBookingRepo = securityBookingRepo;
            _couponScheduleRepo = couponScheduleRepo;
            _productRepo = productRepo;
            _accountEntry = accountEntry;
        }

        private IQueryable<CorporateCoupon> ApplyListFilters(GetCorpRedemptionFilter filter, AppUser user, IQueryable<CorporateCoupon> coupon)
        {
            coupon = coupon.Where(c => c.Position > 0);

            coupon = GenericFilters<CorporateCoupon>.ApplyOwnerFilter(filter.Filter_by, user, coupon);

            if (!string.IsNullOrEmpty(filter.Search))
            {
                coupon = coupon.Where(c => c.SecurityBooking.Issuer.ToLower().Trim() == filter.Search.ToLower().Trim());
            }

            if (filter.MaturityDate is not null)
                coupon = coupon.Where(c => c.SecurityBooking.MaturityDate == filter.MaturityDate.Value);

            if (filter.Start_Date is not null)
                coupon = coupon.Where(c => c.SecurityBooking.MaturityDate >= filter.Start_Date);

            if (filter.End_Date is not null)
                coupon = coupon.Where(c => c.SecurityBooking.MaturityDate <= filter.End_Date);

            return coupon;
        }

        public async Task<PagedResponse<IReadOnlyList<CorporateCouponModel>>> GetAll(GetCorpRedemptionFilter filter, AppUser user)
        {
            //var Security = await _securityBookingRepo.GetAllQueryable(null, null, null);
            var Product = await _productRepo.GetAllQueryable(null, null, null);
            var coupon = await _corporateCouponRepo.GetAllQueryable(null, null, c => c.SecurityBooking);

            coupon = coupon.OrderBy(c => c.CouponDate).AsQueryable();

            coupon = ApplyListFilters(filter, user, coupon);

            var query = from sb in coupon
                            // join p in Product on sb.SecurityBooking.ProductId equals p.Id
                        select new CorporateCouponModel
                        {
                            Id = sb.Id,
                            SecurityBookingId = sb.SecurityBooking.Id,
                            CouponApprovalStatus = sb.CouponApprovalStatus,
                            Position = sb.Position,
                            WithHoldingTax = sb.SecurityBooking.WithHoldingTax,
                            MaturityDate = sb.SecurityBooking.MaturityDate,
                            AmountDue = sb.AmountDue,
                            //   Description = p.Description,
                            //   Currency = p.Currency,
                            Issuer = sb.SecurityBooking.Issuer,
                            Security = sb.Security,
                            //CouponRate = sb,
                            CouponDate = sb.CouponDate,
                            Portfolio_Type_Category = sb.Portfolio_Type_Category,

                        };


            var count = query.Count();

            var pagedResult = query.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<CorporateCouponModel>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }



        public async Task<AppResponse<CorporateCouponDetailModel>> GetDetails(Guid id)
        {
            var record = await _corporateCouponRepo.GetBy(c => c.Id == id);
            if (record is null)
                throw new ValidationException("Record not found");

            var securitybooking = await _securityBookingRepo.GetByIdAsync(record.SecurityBookingId);
            if (securitybooking is null)
                throw new ValidationException("Securing purchase info not found");

            var product = await _productRepo.GetByIdAsync(securitybooking.ProductId);
            if (product is null)
                throw new ValidationException("Product not found");

            var model = new CorporateCouponDetailModel()
            {
                Id = record.Id,
                AmountDue = record.AmountDue,
                CouponApprovalStatus = record.CouponApprovalStatus,
                CouponDate = record.CouponDate,
                Currency = product.Currency,
                Description = "",
                Issuer = securitybooking.Issuer,
                MaturityDate = securitybooking.MaturityDate,
                Position = record.Position,
                WithHoldingTax = product.WithouholdingTax,
                CouponRate = product.CouponRate,
                SecurityBookingId = record.SecurityBookingId,
                CouponPaymentFrequency = product.CouponFrequency,
                DayCountBasis = product.CountBasis,
                Security = securitybooking.SecurityCode,



            };

            return new AppResponse<CorporateCouponDetailModel>(model, "Corporate Coupon details returned successfully", null);

        }

        public async Task<AppResponse<object>> GetCorporateCouponStats(GetCorpRedemptionFilter filter, AppUser user)
        {
            var records = await _corporateCouponRepo.GetAllQueryable(null, null, c => c.SecurityBooking);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var anaytics = new Dictionary<string, int>
            {
                { "All", records.Count() },
                { "Pending", records.Count(c => c.CouponApprovalStatus == CouponApprovalStatus.Pending) }
            };

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<AppResponse<bool>> Approve(Guid corpId, AppUser user, string token)
        {

            var record = await _corporateCouponRepo.GetByIdAsync(corpId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.CouponApprovalStatus == CouponApprovalStatus.Approved || record.CouponApprovalStatus == CouponApprovalStatus.Rejected)
                throw new ValidationException($"This request has already been {record.CouponApprovalStatus}");

            await _accountEntry.Corporate_CouponPay(record.SecurityBookingId, user, record.AmountDue, token);

            record.CouponApprovalStatus = CouponApprovalStatus.Approved;
            record.Approved_By = user.FullName;
            record.Approved_By_Id = user.UserId;
            record.Approved_By_BranchName = user.BranchName;

            record.ApprovedOn = DateTime.UtcNow;

            record.Updated_At = DateTime.UtcNow;

            await _corporateCouponRepo.UpdateAsync(record);

            return new AppResponse<bool>(true, "Corporate Coupon approved", null);
        }


    }
}
