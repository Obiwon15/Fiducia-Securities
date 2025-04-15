using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures
{
    public class GenerateCouponService : IGenerateCouponService
    {
        private readonly IGenericRepository<CorporateCoupon> _corporateCouponRepo;
        //private readonly IGenericRepository<CorporateCouponView> _corporateCouponViewRepo;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;
        private readonly IGenericRepository<CouponSchedule> _couponScheduleRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IAccountEntry _accountEntry;
        private readonly IGenericRepository<CustomerCoupon> _customerCouponRepo;
        private readonly IGenericRepository<SecurityTransaction> _repoSecurityTransaction;
        private readonly IGenericRepository<CustomerSecurityBooking> _repoCustomerBooking;

        public GenerateCouponService(IGenericRepository<CorporateCoupon> corporateCouponRepo, IGenericRepository<SecurityBooking> securityBookingRepo, IGenericRepository<CouponSchedule> couponScheduleRepo, IGenericRepository<Product> productRepo, IAccountEntry accountEntry, IGenericRepository<CustomerCoupon> customerCouponRepo, IGenericRepository<SecurityTransaction> repoSecurityTransaction, IGenericRepository<CustomerSecurityBooking> repoCustomerBooking)
        {
            _corporateCouponRepo = corporateCouponRepo;
            _securityBookingRepo = securityBookingRepo;
            _couponScheduleRepo = couponScheduleRepo;
            _productRepo = productRepo;
            _accountEntry = accountEntry;
            _customerCouponRepo = customerCouponRepo;
            _repoSecurityTransaction = repoSecurityTransaction;
            _repoCustomerBooking = repoCustomerBooking;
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

        public async Task GenerateCustomerCouponforAll()
        {

            var couponDates = await _couponScheduleRepo.GetAllQueryable(null, null, c => c.SecurityBooking);

            await CreateCustomerCouponPayment(couponDates);

        }

        private async Task CreateCouponPayment(IQueryable<CouponSchedule> couponDates)
        {
            TimeOnly time = new TimeOnly(0, 0, 0);
            foreach (var couponDate in couponDates.ToList())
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
                    Portfolio_Type_Category = couponDate.Portfolio_Type_Category,
                    CouponApprovalStatus = CouponApprovalStatus.Pending,

                };
                await _corporateCouponRepo.AddAsync(corporateCoupon);

            }
        }

        private async Task CreateCustomerCouponPayment(IQueryable<CouponSchedule> couponDates)
        {
            TimeOnly time = new TimeOnly(0, 0, 0);
            foreach (var couponDate in couponDates.ToList())
            {

                var existing = await _customerCouponRepo.GetBy(c => c.SecurityBookingId == couponDate.SecurityBookingId
                                                      && c.CouponDate == couponDate.CouponDate);
                if (existing is not null)
                    continue;

                var product = await _productRepo.GetByIdAsync(couponDate.SecurityBooking.ProductId);
                if (product.CouponRate is null)
                    throw new ValidationException($"Coupon Rate is not set for this product, {product.SecurityCode}");

                var customerbookings= await _repoCustomerBooking.GetAllQueryable(c => c.Created_At.Year <= couponDate.CouponDate.Year
                                                                                 && c.Created_At.Month <= couponDate.CouponDate.Month
                                                                                 && c.Created_At.Day <= couponDate.CouponDate.Day
                                                                                 && c.SecurityBooking.MaturityDate >= couponDate.CouponDate
                                                    ,null , c=>c.SecurityBooking);

                foreach (var customerbooking in customerbookings.ToList())
                {
                    var customerCoupon = new CustomerCoupon
                    {
                        SecurityBookingId = couponDate.SecurityBookingId,
                        PortfolioId = customerbooking.CustomerPortfolioId,
                        Security = couponDate.SecurityBooking.SecurityCode,
                        Position = customerbooking.Position,
                        AmountDue = PaymentCouponAmountCalc(customerbooking.Position, product.CouponRate.Value, couponDate.CouponDate.ToDateTime(time)),
                        CouponDate = couponDate.CouponDate,
                        CouponApprovalStatus = CouponApprovalStatus.Pending,

                    };
                    await _customerCouponRepo.AddAsync(customerCoupon);
                }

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
