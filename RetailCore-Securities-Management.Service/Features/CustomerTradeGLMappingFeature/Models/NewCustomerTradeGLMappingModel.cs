using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Exceptions;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models
{
    public class NewCustomerTradeGLMappingModel : IValidatableObject
    {
        public Guid SubPortfolioId { get; set; }
        public Security_Category SecurityCategory { get; set; }

        // Mandatory GL Accounts
        public string CustomerSecuritiesAssetAccount { get; set; }
        public string CustomerSecuritiesAssetAccountName { get; set; }

        public string CustomerAccruedInterestAccount { get; set; }
        public string CustomerAccruedInterestAccountName { get; set; }

        public string CustomerSettlementControlAccount { get; set; }
        public string CustomerSettlementControlAccountName { get; set; }

        public string PendingSettlementAccount { get; set; }
        public string PendingSettlementAccountName { get; set; }

        public string FailedSettlementAccount { get; set; }
        public string FailedSettlementAccountName { get; set; }

        public string SuspenseAccount { get; set; }
        public string SuspenseAccountName { get; set; }

        public string ReversalAccount { get; set; }
        public string ReversalAccountName { get; set; }

        // Optional GL Accounts
        public string TradeReceivableAccount { get; set; }
        public string TradeReceivableAccountName { get; set; }

        public string TradePayableAccount { get; set; }
        public string TradePayableAccountName { get; set; }

        public string ExternalSettlementAccount { get; set; }
        public string ExternalSettlementAccountName { get; set; }

        public Guid? RequestId { get; set; }
        public bool IsDraft { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var result = new List<ValidationResult>();

            if (!IsDraft)
            {
                if (SubPortfolioId == Guid.Empty)
                    result.Add(new ValidationResult("SubPortfolioId is required", new[] { nameof(SubPortfolioId) }));

                if (string.IsNullOrEmpty(CustomerSecuritiesAssetAccount))
                    result.Add(new ValidationResult("CustomerSecuritiesAssetAccount is required", new[] { nameof(CustomerSecuritiesAssetAccount) }));

                if (string.IsNullOrEmpty(CustomerAccruedInterestAccount))
                    result.Add(new ValidationResult("CustomerAccruedInterestAccount is required", new[] { nameof(CustomerAccruedInterestAccount) }));

                if (string.IsNullOrEmpty(CustomerSettlementControlAccount))
                    result.Add(new ValidationResult("CustomerSettlementControlAccount is required", new[] { nameof(CustomerSettlementControlAccount) }));

                if (string.IsNullOrEmpty(PendingSettlementAccount))
                    result.Add(new ValidationResult("PendingSettlementAccount is required", new[] { nameof(PendingSettlementAccount) }));

                if (string.IsNullOrEmpty(FailedSettlementAccount))
                    result.Add(new ValidationResult("FailedSettlementAccount is required", new[] { nameof(FailedSettlementAccount) }));

                if (string.IsNullOrEmpty(SuspenseAccount))
                    result.Add(new ValidationResult("SuspenseAccount is required", new[] { nameof(SuspenseAccount) }));

                if (string.IsNullOrEmpty(ReversalAccount))
                    result.Add(new ValidationResult("ReversalAccount is required", new[] { nameof(ReversalAccount) }));
            }

            if (result.Any())
            {
                var errorModel = new ValidationModel { Errors = result };
                throw new ModelException(errorModel);
            }

            return result;
        }
    }
}
