using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using RetailCore_Securities_Management.Infrastructure;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures
{
    public class GenerateCorporateCoupon : IGenerateCorporateCoupon
    {
        private readonly IGenericRepository<CorporateCoupon> _corporateCouponRepo;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;
        private readonly IGenericRepository<CouponSchedule> _couponScheduleRepo;
        private readonly IGenericRepository<Product> _productRepo;

        public GenerateCorporateCoupon(IGenericRepository<CorporateCoupon> corporateCouponRepo, IGenericRepository<SecurityBooking> securityBookingRepo, IGenericRepository<CouponSchedule> couponScheduleRepo, IGenericRepository<Product> productRepo)
        {
            _corporateCouponRepo = corporateCouponRepo;
            _securityBookingRepo = securityBookingRepo;
            _couponScheduleRepo = couponScheduleRepo;
            _productRepo = productRepo;
        }


        public async Task GenerateCorporateCouponAsync(DateOnly dueDate)
        {
             dueDate = DateOnly.FromDateTime(DateTime.Now);
            var couponDates = await _couponScheduleRepo.GetAllQueryable(c => c.CouponDate == dueDate, null, c => c.SecurityBooking);

            TimeOnly time = new TimeOnly(0, 0, 0);
            foreach (var couponDate in couponDates)
            {

                var existing = await _corporateCouponRepo.GetBy(c => c.SecurityBookingId == couponDate.SecurityBookingId
                                                      && c.CouponDate.Date.Year == couponDate.CouponDate.Year
                                                      && c.CouponDate.Date.Month == couponDate.CouponDate.Month
                                                      && c.CouponDate.Date.Day == couponDate.CouponDate.Day);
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
                    CouponDate = couponDate.CouponDate.ToDateTime(time),
                    CouponApprovalStatus = CouponApprovalStatus.Pending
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
    }
}
