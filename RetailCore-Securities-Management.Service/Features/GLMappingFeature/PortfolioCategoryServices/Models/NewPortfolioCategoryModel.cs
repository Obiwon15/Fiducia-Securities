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
        public Portfolio_Type_Sub_Category Sub_Category { get; set; }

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

        public Guid? RequestId { get; set; }
        public bool IsDraft { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var result = new List<ValidationResult>();


            if (!IsDraft)
            {
                switch (Category)
                {
                    case  Portfolio_Type_Category.FVPL:
                        result.AddRange( ValidateFPVL(result,this));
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


            return results;
        }
    }
}
