
namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures
{
    public interface IGenerateCorporateCoupon
    {
      //  static abstract decimal PaymentCouponAmountCalc(decimal faceValue, decimal couponRate, DateTime couponDate);
        Task GenerateCorporateCouponAsync(DateOnly dueDate);
    }
}