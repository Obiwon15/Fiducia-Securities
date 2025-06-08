using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Validators
{
    public class ValidationResult
    {
        public bool IsValid { get; set; }
        public string PropertyName { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class SoloTradeImportValidator
    {
        private readonly Dictionary<string, Func<SoloTradeImportResponseModel, ValidationResult>> validationRules;

        public SoloTradeImportValidator()
        {
            validationRules = new Dictionary<string, Func<SoloTradeImportResponseModel, ValidationResult>>
            {
                {
                    nameof(SoloTradeImportResponseModel.ProductId),
                    response => new ValidationResult
                    {
                        IsValid = response.ProductId != Guid.Empty,
                        PropertyName = nameof(SoloTradeImportResponseModel.ProductId),
                        ErrorMessage = "Product ID is required"
                    }
                },
                {
                    nameof(SoloTradeImportResponseModel.TradeDate),
                    response => new ValidationResult
                    {
                        IsValid = response.TradeDate != default,
                        PropertyName = nameof(SoloTradeImportResponseModel.TradeDate),
                        ErrorMessage = "Trade Date is required"
                    }
                },
                {
                    nameof(SoloTradeImportResponseModel.ValueDate),
                    response => new ValidationResult
                    {
                        IsValid = response.ValueDate != default,
                        PropertyName = nameof(SoloTradeImportResponseModel.ValueDate),
                        ErrorMessage = "Value Date is required"
                    }
                },
                {
                    nameof(SoloTradeImportResponseModel.FaceValue),
                    response => new ValidationResult
                    {
                        IsValid = response.FaceValue > 0,
                        PropertyName = nameof(SoloTradeImportResponseModel.FaceValue),
                        ErrorMessage = "Face Value must be greater than 0"
                    }
                },
                {
                    nameof(SoloTradeImportResponseModel.Price),
                    response => new ValidationResult
                    {
                        IsValid = response.Price > 0,
                        PropertyName = nameof(SoloTradeImportResponseModel.Price),
                        ErrorMessage = "Price must be greater than 0"
                    }
                },
                {
                    nameof(SoloTradeImportResponseModel.Consideration),
                    response => new ValidationResult
                    {
                        IsValid = response.Consideration > 0,
                        PropertyName = nameof(SoloTradeImportResponseModel.Consideration),
                        ErrorMessage = "Consideration must be greater than 0"
                    }
                },
                {
                    nameof(SoloTradeImportResponseModel.Commission),
                    response => new ValidationResult
                    {
                        IsValid = response.Commission >= 0,
                        PropertyName = nameof(SoloTradeImportResponseModel.Commission),
                        ErrorMessage = "Commission must be greater than or equal to 0"
                    }
                },
                {
                    nameof(SoloTradeImportResponseModel.FMDQCharge),
                    response => new ValidationResult
                    {
                        IsValid = response.FMDQCharge >= 0,
                        PropertyName = nameof(SoloTradeImportResponseModel.FMDQCharge),
                        ErrorMessage = "FMDQ Charge must be greater than or equal to 0"
                    }
                }
            };
        }

        public List<string> Validate(SoloTradeImportResponseModel response)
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