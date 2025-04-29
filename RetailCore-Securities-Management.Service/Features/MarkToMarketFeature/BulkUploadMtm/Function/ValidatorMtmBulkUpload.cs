using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Model;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Function
{
    //Validation Logic
    public class ValidationResult
    {
        public bool IsValid { get; set; }
        public string PropertyName { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class ValidatorMtmBulkUpload
    {
        //private static readonly HashSet<string> ValidTransactionTypes = new HashSet<string> { "B", "T", "S" };
        private readonly Dictionary<string, Func<BulkMtmImportResponseModel, ValidationResult>> validationRules;

        public ValidatorMtmBulkUpload()
        {
            validationRules = new Dictionary<string, Func<BulkMtmImportResponseModel, ValidationResult>>
            {
                {
                    nameof(BulkMtmImportResponseModel.InstrumentName),
                    response => new ValidationResult
                    {
                        IsValid = response.InstrumentName != null,
                        PropertyName = nameof(BulkMtmImportResponseModel.InstrumentName),
                        ErrorMessage = "Instrument Name is required"
                    }
                },
                {
                    nameof(BulkMtmImportResponseModel.RevaluationDate),
                    response => new ValidationResult
                    {
                        IsValid = response.RevaluationDate != null,
                        PropertyName = nameof(BulkMtmImportResponseModel.RevaluationDate),
                        ErrorMessage = "Revaluation Date is required"
                    }
                },
                //{
                //    nameof(BulkMtmImportResponseModel.PreviousPrice),
                //    response => new ValidationResult
                //    {
                //        IsValid = response.PreviousPrice != null,
                //        PropertyName = nameof(BulkMtmImportResponseModel.PreviousPrice),
                //        ErrorMessage = "Previous Price is required"
                //    }
                //},
                //{
                //    nameof(BulkMtmImportResponseModel.NewPrice),
                //    response => new ValidationResult
                //    {
                //        IsValid = response.NewPrice != null,
                //        PropertyName = nameof(BulkMtmImportResponseModel.NewPrice),
                //        ErrorMessage = "New Price is required"
                //    }
                //},
                //{
                //    nameof(BulkMtmImportResponseModel.ClosingRate),
                //    response => new ValidationResult
                //    {
                //        IsValid = response.ClosingRate != null,
                //        PropertyName = nameof(BulkMtmImportResponseModel.ClosingRate),
                //        ErrorMessage = "Closing Rate is required"
                //    }
                //},
                //{
                //    nameof(BulkMtmImportResponseModel.PreviousYield),
                //    response => new ValidationResult
                //    {
                //        IsValid = response.PreviousYield != null,
                //        PropertyName = nameof(BulkMtmImportResponseModel.PreviousYield),
                //        ErrorMessage = "Previous Yield is required"
                //    }
                //},
                //{
                //    nameof(BulkMtmImportResponseModel.NewYield),
                //    response => new ValidationResult
                //    {
                //        IsValid = response.NewYield != null,
                //        PropertyName = nameof(BulkMtmImportResponseModel.NewYield),
                //        ErrorMessage = "New Yield is required"
                //    }
                //},
                //{
                //    nameof(BulkMtmImportResponseModel.PreviousRate),
                //    response => new ValidationResult
                //    {
                //        IsValid = response.PreviousRate != null,
                //        PropertyName = nameof(BulkMtmImportResponseModel.PreviousRate),
                //        ErrorMessage = "Previous Rate is required"
                //    }
                //},
                //{
                //    nameof(BulkMtmImportResponseModel.NewRate),
                //    response => new ValidationResult
                //    {
                //        IsValid = response.NewRate != null,
                //        PropertyName = nameof(BulkMtmImportResponseModel.NewRate),
                //        ErrorMessage = "New Rate is required"
                //    }
                //},
                {
                    nameof(BulkMtmImportResponseModel.ProductType),
                    response => new ValidationResult
                    {
                        IsValid = response.ProductType != null,
                        PropertyName = nameof(BulkMtmImportResponseModel.ProductType),
                        ErrorMessage = "Product Type is required"
                    }
                }
            };
        }

        public List<string> Validate(BulkMtmImportResponseModel response)
        {
            var errors = new List<string>();

            foreach (var rule in validationRules)
            {
                var validationResult = rule.Value(response);
                if (!validationResult.IsValid)
                {
                    errors.Add($"{validationResult.ErrorMessage}");
                }
            }

            return errors;
        }
    }
}
