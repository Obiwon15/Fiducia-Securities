using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    //[Authorize]
    [ApiVersion("1.0")]
    public class CalculateController : BaseApiController
    {
        private readonly IBondCalculationService _bondCalculationService;
        public CalculateController(IBondCalculationService bondCalculationService)
        {
            _bondCalculationService = bondCalculationService;
        }
        [HttpPost("all-bond-calc")]
        public async Task<IActionResult> AllBondCalc([FromBody] CalcInvestmentBondModel model)
        {
            var response = _bondCalculationService.AllBondCalc(model);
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
