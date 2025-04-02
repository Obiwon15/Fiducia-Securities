using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures.Model;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures
{
    public class GenerateCorporateCoupon : IGenerateCorporateCoupon
    {
        private readonly IGenericRepository<CorporateCoupon> _corporateCouponRepo;
        //private readonly IGenericRepository<CorporateCouponView> _corporateCouponViewRepo;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;
        private readonly IGenericRepository<CouponSchedule> _couponScheduleRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IAccountEntry _accountEntry;

        public GenerateCorporateCoupon(IGenericRepository<CorporateCoupon> corporateCouponRepo, IGenericRepository<SecurityBooking> securityBookingRepo, IGenericRepository<CouponSchedule> couponScheduleRepo, IGenericRepository<Product> productRepo, IAccountEntry accountEntry)
        {
            _corporateCouponRepo = corporateCouponRepo;
            _securityBookingRepo = securityBookingRepo;
            _couponScheduleRepo = couponScheduleRepo;
            _productRepo = productRepo;
            _accountEntry = accountEntry;
        }


        public async Task GenerateCorporateCouponAsync(DateOnly dueDate)
        {
            dueDate = DateOnly.FromDateTime(DateTime.Now);
            var couponDates = await _couponScheduleRepo.GetAllQueryable(c => c.CouponDate == dueDate, null, c => c.SecurityBooking);

            await CreateCouponPayment(couponDates);

        }

        public async Task GenerateCorporateCouponforAll()
        {

            var couponDates = await _couponScheduleRepo.GetAllQueryable(null, null, c => c.SecurityBooking);

            await CreateCouponPayment(couponDates);

        }

        private async Task CreateCouponPayment(IQueryable<CouponSchedule> couponDates)
        {
            TimeOnly time = new TimeOnly(0, 0, 0);
            foreach (var couponDate in couponDates)
            {

                var existing = await _corporateCouponRepo.GetBy(c => c.SecurityBookingId == couponDate.SecurityBookingId
                                                      && c.CouponDate == couponDate.CouponDate);
                if (existing is not null)
                    continue;

                var product = await _productRepo.GetByIdAsync(couponDate.SecurityBooking.ProductId);
                if (product.CouponRate is null)
                    throw new ValidationException($"Coupon Rate is not set for this product, {product.SecurityCode}");

                var corporateCoupon = new CorporateCoupon
                {
                    SecurityBookingId = couponDate.SecurityBookingId,
                    Security = couponDate.SecurityBooking.SecurityCode,
                    Position = couponDate.SecurityBooking.Position,
                    AmountDue = PaymentCouponAmountCalc(couponDate.SecurityBooking.Position, product.CouponRate.Value, couponDate.CouponDate.ToDateTime(time)),
                    CouponDate = couponDate.CouponDate,
                    CouponApprovalStatus = CouponApprovalStatus.Pending,

                };
                await _corporateCouponRepo.AddAsync(corporateCoupon);

            }
        }

        private static decimal PaymentCouponAmountCalc(decimal faceValue, decimal couponRate, DateTime couponDate)
        {
            //TODO: Coupon can be 1year now for Angola bond, 

            var compInterestInterval = 2; // Coupon Interval is always Semi-Annual
            decimal tenor = 0;
            decimal totalDaysInYear = 0;
            if (DateTime.IsLeapYear(couponDate.Year))
            {
                tenor = 182;
                totalDaysInYear = 366;
            }
            else
            {
                tenor = 181;
                totalDaysInYear = 365;
            }

            var cRate = couponRate / 100;
            var tenorPerYear = tenor / totalDaysInYear;
            var result = faceValue * cRate * tenorPerYear;
            return Math.Round(result, 2);
        }



        public async Task<PagedResponse<IReadOnlyList<CorporateCouponModel>>> GetAll(GetCorpRedemptionFilter filter, AppUser user)
        {
            //var Security = await _securityBookingRepo.GetAllQueryable(null, null, null);
            var Product = await _productRepo.GetAllQueryable(null, null, null);
            var coupon = await _corporateCouponRepo.GetAllQueryable(null, null, c => c.SecurityBooking);

            coupon = coupon.OrderByDescending(c => c.Updated_At).AsQueryable();

            coupon = coupon.Where(c => c.Position > 0);

            if (!string.IsNullOrEmpty(filter.Search))
            {
                coupon = coupon.Where(c => c.SecurityBooking.Issuer.ToLower().Trim() == filter.Search.ToLower().Trim());
            }


            if (filter.Start_Date is not null)
                coupon = coupon.Where(c => c.SecurityBooking.MaturityDate >= filter.Start_Date);

            if (filter.End_Date is not null)
                coupon = coupon.Where(c => c.SecurityBooking.MaturityDate <= filter.End_Date);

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

        public async Task<AppResponse<object>> GetCorporateCouponStats(AppUser user)
        {
            var records = await _corporateCouponRepo.GetAllQueryable(c=>c.CouponApprovalStatus == CouponApprovalStatus.Pending, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();


            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());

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


            return new AppResponse<bool>(true, "Corporate Coupon approved", null);
        }


        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {

            var record = await _corporateCouponRepo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Record with id not found");

            if (record.CouponApprovalStatus == CouponApprovalStatus.Approved)
                throw new ValidationException("You cant delete a corporate coupon that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _corporateCouponRepo.UpdateAsync(record);


            return new AppResponse<bool>(true, "Record has been deleted", null);

        }
    }
}
