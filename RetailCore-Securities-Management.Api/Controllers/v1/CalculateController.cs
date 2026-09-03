using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    //[Authorize]
    [ApiVersion("1.0")]
    public class CalculateController : BaseApiController
    {
        private readonly IBondCalculationService _bondCalculationService;
        private readonly IDiscountCalculatorService _discountCalculatorService;
        public CalculateController(IBondCalculationService bondCalculationService, IDiscountCalculatorService discountCalculatorService)
        {
            _bondCalculationService = bondCalculationService;
            _discountCalculatorService = discountCalculatorService;
        }
        [HttpPost("all-bond-calc")]
        public async Task<IActionResult> AllBondCalc([FromBody] CalcInvestmentBondModel model)
        {
            var response = _bondCalculationService.AllBondCalc(model, true);
            return Ok(response);
        }

        [HttpPost("all-pn-discount-calc")]
        public async Task<IActionResult> AllDiscountCalcPN([FromBody] DiscountCalcPNModel model)
        {
            var response = _discountCalculatorService.All_PN_Calculation(model, true);
            return Ok(response);
        }

        [HttpPost("all-ntb-discount-calc")]
        public async Task<IActionResult> AllDiscountCalcNTB([FromBody] DiscountCalcNTBModel model)
        {
            var response = _discountCalculatorService.All_NTB_Calculation(model, true);
            return Ok(response);
        }

        [HttpPost("all-treasury-bill-calc")]
        public async Task<IActionResult> AllTreasuryCalc([FromBody] DiscountCalcModel model)
        {
            var response = _discountCalculatorService.AllTreasuryBillCalculation(model, true);
            return Ok(response);
        }

        [HttpPost("test-calc")]
        public async Task<IActionResult> test([FromBody] CalcInvestmentBondModel model)
        {
            var response = _bondCalculationService.AllBondCalc(model);
            return Ok(response);
        }

        [AllowAnonymous]
        [HttpPost("test-journal-entries")]
        public async Task<IActionResult> JournalEntriesTest(decimal faceValue, decimal consideration, decimal price,
            decimal couponRate, decimal position, decimal currentDsPrAmt,
            DateOnly valueDate, DateOnly maturityDate)
        {
            var response = await _bondCalculationService.TestJournalEntries(CurrentUser, faceValue, consideration, price, 0, 
                couponRate, position, currentDsPrAmt,
                valueDate, maturityDate, GetBearerToken());
            return Ok(response);
        }
    }
}
