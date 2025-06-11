using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Validators
{
    public class ValidationResult
    {
        public bool IsValid { get; set; }
        public string PropertyName { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class TPSImportValidator
    {
        private readonly Dictionary<string, Func<TPSImportResponseModel, ValidationResult>> validationRules;

        public TPSImportValidator()
        {
            validationRules = new Dictionary<string, Func<TPSImportResponseModel, ValidationResult>>
            {
                {
                    nameof(TPSImportResponseModel.ProductId),
                    response => new ValidationResult
                    {
                        IsValid = response.ProductId != Guid.Empty,
                        PropertyName = nameof(TPSImportResponseModel.ProductId),
                        ErrorMessage = "Product ID is required"
                    }
                },
                {
                    nameof(TPSImportResponseModel.TradeDate),
                    response => new ValidationResult
                    {
                        IsValid = response.TradeDate != default,
                        PropertyName = nameof(TPSImportResponseModel.TradeDate),
                        ErrorMessage = "Trade Date is required"
                    }
                },
                {
                    nameof(TPSImportResponseModel.ValueDate),
                    response => new ValidationResult
                    {
                        IsValid = response.ValueDate != default,
                        PropertyName = nameof(TPSImportResponseModel.ValueDate),
                        ErrorMessage = "Value Date is required"
                    }
                },
                {
                    nameof(TPSImportResponseModel.FaceValue),
                    response => new ValidationResult
                    {
                        IsValid = response.FaceValue > 0,
                        PropertyName = nameof(TPSImportResponseModel.FaceValue),
                        ErrorMessage = "Face Value must be greater than 0"
                    }
                },
                {
                    nameof(TPSImportResponseModel.Price),
                    response => new ValidationResult
                    {
                        IsValid = response.Price > 0,
                        PropertyName = nameof(TPSImportResponseModel.Price),
                        ErrorMessage = "Price must be greater than 0"
                    }
                },
                {
                    nameof(TPSImportResponseModel.Consideration),
                    response => new ValidationResult
                    {
                        IsValid = response.Consideration > 0,
                        PropertyName = nameof(TPSImportResponseModel.Consideration),
                        ErrorMessage = "Consideration must be greater than 0"
                    }
                },
                {
                    nameof(TPSImportResponseModel.Commission),
                    response => new ValidationResult
                    {
                        IsValid = response.Commission >= 0,
                        PropertyName = nameof(TPSImportResponseModel.Commission),
                        ErrorMessage = "Commission must be greater than or equal to 0"
                    }
                },
                {
                    nameof(TPSImportResponseModel.FMDQCharge),
                    response => new ValidationResult
                    {
                        IsValid = response.FMDQCharge >= 0,
                        PropertyName = nameof(TPSImportResponseModel.FMDQCharge),
                        ErrorMessage = "FMDQ Charge must be greater than or equal to 0"
                    }
                }
            };
        }

        public List<string> Validate(TPSImportResponseModel response)
        {
            var errors = new List<string>();

            foreach (var rule in validationRules)
            {
                var validationResult = rule.Value(response);
                if (!validationResult.IsValid)
                {
                    errors.Add(validationResult.ErrorMessage);
                }
            }

            if (response.ProductType == Domain.Entities.ProductType.InterestBearing && response.Yield == null)
            {
                errors.Add("Yield is required for Interest-Bearing instrument");
            }
            else if (response.ProductType == Domain.Entities.ProductType.NonInterestBearing && response.DiscountRate == null)
            {
                errors.Add("Discount Rate is required for Discounted instrument");
            }

            return errors;
        }
    }
}
