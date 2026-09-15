using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Exceptions;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models
{
    public class NewPortfolioCategoryModel: IValidatableObject
    {
        public Portfolio_Type_Category Category { get; set; }
        public Security_Category Sub_Category { get; set; }

        public string FaceValueAccount { get; set; }
        public string FaceValueAccountName { get; set; }
        public string CouponRecievableAccount { get; set; }
        public string CouponRecievableAccountName { get; set; }
        public string Discount_PremiumAccount { get; set; }
        public string Discount_PremiumAccountName { get; set; }
        public string PorLAccount { get; set; }
        public string PorLAccountName { get; set; }
        public string NewInvestmentAccount { get; set; }
        public string NewInvestmentAccountName { get; set; }
        public string Mtm_Adjustment_Account { get; set; }
        public string Mtm_Adjustment_AccountName { get; set; }
        public string CBN_NostroAccount { get; set; }
        public string CBN_NostroAccountName { get; set; }

        //fvoci
        public string ReserveAccount { get; set; }
        public string ReserveAccountName { get; set; }

        // Third Party Settlement GL Mapping
        public string InterestBearingNetSettlementAccount { get; set; }
        public string InterestBearingNetSettlementAccountName { get; set; }
        public string DiscountNetSettlementAccount { get; set; }
        public string DiscountNetSettlementAccountName { get; set; }
        // Third Party Solo Trade GL Mapping
        public string InterestBearingConsiderationAccount { get; set; }
        public string InterestBearingConsiderationAccountName { get; set; }
        public string DiscountConsiderationAccount { get; set; }
        public string DiscountConsiderationAccountName { get; set; }
        
        public string ShortSaleHoldingAccount { get; set; }
        public string ShortSaleHoldingAccountName { get; set; }
        public string ShortSaleFaceValueAccount { get; set; }      // SEC-284: short face value GL (optional)
        public string ShortSaleFaceValueAccountName { get; set; }
        public string InterestExpenseAccount { get; set; }
        public string InterestExpenseAccountName { get; set; }
        public string AccruedInterestPayableAccount { get; set; }
        public string AccruedInterestPayableAccountName { get; set; }
        public string PremiumAccount { get; set; }
        public string PremiumAccountName { get; set; }
        public string TradingSecuritiesLiabilityAccount { get; set; }
        public string TradingSecuritiesLiabilityAccountName { get; set; }

        public Guid? RequestId { get; set; }
        public bool IsDraft { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var result = new List<ValidationResult>();

            if (!IsDraft)
            {
                switch (Category)
                {
                    case Portfolio_Type_Category.FVPL:
                        result.AddRange(ValidateFPVL(result, this));
                        break;
                    case Portfolio_Type_Category.ThirdPartySettlement:
                        if (string.IsNullOrEmpty(InterestBearingNetSettlementAccount))
                            result.Add(new ValidationResult("InterestBearingNetSettlementAccount is required", new[] { nameof(InterestBearingNetSettlementAccount) }));
                        if (string.IsNullOrEmpty(DiscountNetSettlementAccount))
                            result.Add(new ValidationResult("DiscountNetSettlementAccount is required", new[] { nameof(DiscountNetSettlementAccount) }));
                        break;
                    case Portfolio_Type_Category.ThirdPartySoloTrade:
                        if (string.IsNullOrEmpty(InterestBearingConsiderationAccount))
                            result.Add(new ValidationResult("InterestBearingConsiderationAccount is required", new[] { nameof(InterestBearingConsiderationAccount) }));
                        if (string.IsNullOrEmpty(DiscountConsiderationAccount))
                            result.Add(new ValidationResult("DiscountConsiderationAccount is required", new[] { nameof(DiscountConsiderationAccount) }));
                        break;
                }
            }

            if (result.Any())
            {
                var errorModel = new ValidationModel()
                {
                    Errors = result
                };
                throw new ModelException(errorModel);
            }

            return result;
        }

        private static List<ValidationResult> ValidateFPVL(List<ValidationResult> results, NewPortfolioCategoryModel model)
        {
            if (string.IsNullOrEmpty(model.NewInvestmentAccount))
                results.Add(new ValidationResult("NewInvestmentAccount is required", new[] { nameof(model.NewInvestmentAccount) }));

            if(string.IsNullOrEmpty(model.CBN_NostroAccount))
                results.Add(new ValidationResult("CBN_NostroAccount is required", new[] { nameof(model.CBN_NostroAccount) }));

            if (string.IsNullOrEmpty(model.Mtm_Adjustment_Account))
                results.Add(new ValidationResult("Mtm_Adjustment_Account is required", new[] { nameof(model.Mtm_Adjustment_Account) }));

            if (string.IsNullOrEmpty(model.PorLAccount))
                results.Add(new ValidationResult("PorLAccount is required", new[] { nameof(model.PorLAccount) }));
          
            if (string.IsNullOrEmpty(model.Discount_PremiumAccount))
                results.Add(new ValidationResult("Discount_PremiumAccount is required", new[] { nameof(model.Discount_PremiumAccount) }));

            if (string.IsNullOrEmpty(model.CouponRecievableAccount))
                results.Add(new ValidationResult("CouponRecievableAccount is required", new[] { nameof(model.CouponRecievableAccount) }));

            //if (string.IsNullOrEmpty(model.h))
             //   results.Add(new ValidationResult("FaceValueAccount is required", new[] { nameof(model.FaceValueAccount) }));


            return results;
        }
    }
}
