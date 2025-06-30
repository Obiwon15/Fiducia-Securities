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
