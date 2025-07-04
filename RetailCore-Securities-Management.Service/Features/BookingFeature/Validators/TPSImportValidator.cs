using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Function;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Validators
{
    public class TPSImportValidator
    {
        private readonly Dictionary<string, Func<TPSImportResponseModel, ValidationResult>> _fieldValidations;

        public TPSImportValidator()
        {
            _fieldValidations = new Dictionary<string, Func<TPSImportResponseModel, ValidationResult>>
            {
                //[nameof(TPSImportResponseModel.ProductId)] = r => ValidateGuid(r.ProductId, nameof(TPSImportResponseModel.ProductId), "Product ID is required"),
                [nameof(TPSImportResponseModel.TradeDate)] = r => ValidateDateOnly(r.TradeDate, nameof(TPSImportResponseModel.TradeDate), "Trade Date is required"),
                [nameof(TPSImportResponseModel.ValueDate)] = r => ValidateDateOnly(r.ValueDate, nameof(TPSImportResponseModel.ValueDate), "Value Date is required"),
                [nameof(TPSImportResponseModel.FaceValue)] = r => ValidateDecimalGreaterThanZero(r.FaceValue, nameof(TPSImportResponseModel.FaceValue), "Face Value must be greater than 0"),
                //[nameof(TPSImportResponseModel.Price)] = r => ValidateDecimalGreaterThanZero(r.Price, nameof(TPSImportResponseModel.Price), "Price must be greater than 0"),
                //[nameof(TPSImportResponseModel.Consideration)] = r => ValidateDecimalGreaterThanZero(r.Consideration, nameof(TPSImportResponseModel.Consideration), "Consideration must be greater than 0"),
                [nameof(TPSImportResponseModel.Commission)] = r => ValidateDecimalNotNegative(r.Commission, nameof(TPSImportResponseModel.Commission), "Commission must be greater than or equal to 0"),
                [nameof(TPSImportResponseModel.FMDQCharge)] = r => ValidateDecimalNotNegative(r.FMDQCharge, nameof(TPSImportResponseModel.FMDQCharge), "FMDQ Charge must be greater than or equal to 0")
            };
        }

        public List<string> Validate(TPSImportResponseModel model)
        {
            var errors = new List<string>();

            // Run individual field validations
            foreach (var rule in _fieldValidations.Values)
            {
                var result = rule(model);
                if (!result.IsValid)
                    errors.Add(result.ErrorMessage);
            }

            // Run cross-field conditional validation based on ProductType
            errors.AddRange(ValidateByProductType(model));

            return errors;
        }

        private static List<string> ValidateByProductType(TPSImportResponseModel model)
        {
            var errors = new List<string>();

            //if (model.ProductType == ProductType.InterestBearing)
            //{
            //    if (!model.Yield.HasValue)
            //        errors.Add("Yield is required for Interest-Bearing instruments.");
            //}
            //else if (model.ProductType == ProductType.NonInterestBearing)
            //{
            //    if (!model.DiscountRate.HasValue)
            //        errors.Add("Discount Rate is required for Discounted instruments.");
            //}

            return errors;
        }

        // Helper methods
        private static ValidationResult ValidateGuid(Guid value, string field, string message) =>
            new ValidationResult
            {
                IsValid = value != Guid.Empty,
                PropertyName = field,
                ErrorMessage = message
            };

        private static ValidationResult ValidateDateOnly(DateOnly value, string field, string message) =>
            new ValidationResult
            {
                IsValid = value != default,
                PropertyName = field,
                ErrorMessage = message
            };

        private static ValidationResult ValidateDecimalGreaterThanZero(decimal value, string field, string message) =>
            new ValidationResult
            {
                IsValid = value > 0,
                PropertyName = field,
                ErrorMessage = message
            };

        private static ValidationResult ValidateDecimalNotNegative(decimal value, string field, string message) =>
            new ValidationResult
            {
                IsValid = value >= 0,
                PropertyName = field,
                ErrorMessage = message
            };
    }




    //public class ValidationResult
    //{
    //    public bool IsValid { get; set; }
    //    public string PropertyName { get; set; }
    //    public string ErrorMessage { get; set; }
    //}

    //public class TPSImportValidator
    //{
    //    private readonly Dictionary<string, Func<TPSImportResponseModel, ValidationResult>> validationRules;

    //    public TPSImportValidator()
    //    {
    //        validationRules = new Dictionary<string, Func<TPSImportResponseModel, ValidationResult>>
    //        {
    //            {
    //                nameof(TPSImportResponseModel.ProductId),
    //                response => new ValidationResult
    //                {
    //                    IsValid = response.ProductId != Guid.Empty,
    //                    PropertyName = nameof(TPSImportResponseModel.ProductId),
    //                    ErrorMessage = "Product ID is required"
    //                }
    //            },
    //            {
    //                nameof(TPSImportResponseModel.TradeDate),
    //                response => new ValidationResult
    //                {
    //                    IsValid = response.TradeDate != default,
    //                    PropertyName = nameof(TPSImportResponseModel.TradeDate),
    //                    ErrorMessage = "Trade Date is required"
    //                }
    //            },
    //            {
    //                nameof(TPSImportResponseModel.ValueDate),
    //                response => new ValidationResult
    //                {
    //                    IsValid = response.ValueDate != default,
    //                    PropertyName = nameof(TPSImportResponseModel.ValueDate),
    //                    ErrorMessage = "Value Date is required"
    //                }
    //            },
    //            {
    //                nameof(TPSImportResponseModel.FaceValue),
    //                response => new ValidationResult
    //                {
    //                    IsValid = response.FaceValue > 0,
    //                    PropertyName = nameof(TPSImportResponseModel.FaceValue),
    //                    ErrorMessage = "Face Value must be greater than 0"
    //                }
    //            },
    //            {
    //                nameof(TPSImportResponseModel.Price),
    //                response => new ValidationResult
    //                {
    //                    IsValid = response.Price > 0,
    //                    PropertyName = nameof(TPSImportResponseModel.Price),
    //                    ErrorMessage = "Price must be greater than 0"
    //                }
    //            },
    //            {
    //                nameof(TPSImportResponseModel.Consideration),
    //                response => new ValidationResult
    //                {
    //                    IsValid = response.Consideration > 0,
    //                    PropertyName = nameof(TPSImportResponseModel.Consideration),
    //                    ErrorMessage = "Consideration must be greater than 0"
    //                }
    //            },
    //            {
    //                nameof(TPSImportResponseModel.Commission),
    //                response => new ValidationResult
    //                {
    //                    IsValid = response.Commission >= 0,
    //                    PropertyName = nameof(TPSImportResponseModel.Commission),
    //                    ErrorMessage = "Commission must be greater than or equal to 0"
    //                }
    //            },
    //            {
    //                nameof(TPSImportResponseModel.FMDQCharge),
    //                response => new ValidationResult
    //                {
    //                    IsValid = response.FMDQCharge >= 0,
    //                    PropertyName = nameof(TPSImportResponseModel.FMDQCharge),
    //                    ErrorMessage = "FMDQ Charge must be greater than or equal to 0"
    //                }
    //            }
    //        };
    //    }

    //    public List<string> Validate(TPSImportResponseModel response)
    //    {
    //        var errors = new List<string>();

    //        foreach (var rule in validationRules)
    //        {
    //            var validationResult = rule.Value(response);
    //            if (!validationResult.IsValid)
    //            {
    //                errors.Add(validationResult.ErrorMessage);
    //            }
    //        }

    //        if (response.ProductType == Domain.Entities.ProductType.InterestBearing && response.Yield == null)
    //        {
    //            errors.Add("Yield is required for Interest-Bearing instrument");
    //        }
    //        else if (response.ProductType == Domain.Entities.ProductType.NonInterestBearing && response.DiscountRate == null)
    //        {
    //            errors.Add("Discount Rate is required for Discounted instrument");
    //        }

    //        return errors;
    //    }
    //}
}
