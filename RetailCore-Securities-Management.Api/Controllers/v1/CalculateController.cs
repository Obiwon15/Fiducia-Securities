using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class CalculateController : BaseApiController
    {
        [HttpPost("all-bond-calc")]
        public async Task<IActionResult> AllBondCalc([FromBody] CalcInvestmentBondModel model)
        {
            decimal accruedInterest = 0;
            decimal faceValue = 0;
            decimal couponAmount = 0;

            var interestRateAmount = InvestmentBookingService.CalcInterestAmount(model.Principal, model.InterestRate, model.Tenor);

            if (model.ValueDate != null && model.MaturityDate != null && model.CouponRate != null && model.Interval != null)
            {
                accruedInterest = InvestmentBookingService.Accrint(model.ValueDate.Value, model.MaturityDate.Value, model.CouponRate.Value, model.Interval.Value);
            }

            if (model.CleanPrice != null && accruedInterest != 0)
            {
                faceValue = InvestmentBookingService.CalcFaceValue(model.Principal, model.CleanPrice.Value, accruedInterest);
            }

            if (model.CouponRate != null && faceValue != 0 && model.ValueDate != null && model.MaturityDate != null)
            {
                couponAmount = InvestmentBookingService.CalcCouponAmount(faceValue, model.CouponRate.Value, model.ValueDate.Value, model.MaturityDate.Value);
            }

            var result = new
            {
                InterestAmount = interestRateAmount,
                AccruedInterest = Math.Round(accruedInterest, 2),
                FaceValue = Math.Floor(faceValue / 1000) * 1000,
                CouponAmount = couponAmount
            };
            return Ok(new AppResponse<object>(result));
        }
    }
}
