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
        private readonly Dictionary<string, Func<BulkMtmImportResponseModel, ValidationResult>> validationRules;

        public ValidatorMtmBulkUpload()
        {
            validationRules = new Dictionary<string, Func<BulkMtmImportResponseModel, ValidationResult>>
            {
                {
                    nameof(BulkMtmImportResponseModel.InstrumentName),
                    response => new ValidationResult
                    {
                        IsValid = !string.IsNullOrWhiteSpace(response.InstrumentName),
                        PropertyName = nameof(BulkMtmImportResponseModel.InstrumentName),
                        ErrorMessage = "Instrument Name is required"
                    }
                },
                {
                    nameof(BulkMtmImportResponseModel.RevaluationDate),
                    response => new ValidationResult
                    {
                        IsValid = response.RevaluationDate != default,
                        PropertyName = nameof(BulkMtmImportResponseModel.RevaluationDate),
                        ErrorMessage = "Valuation Date is required"
                    }
                },
                {
                    nameof(BulkMtmImportResponseModel.MarketPrice),
                    response => new ValidationResult
                    {
                        IsValid = response.MarketPrice.HasValue && response.MarketPrice.Value > 0,
                        PropertyName = nameof(BulkMtmImportResponseModel.MarketPrice),
                        ErrorMessage = "Market Price is required"
                    }
                },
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
