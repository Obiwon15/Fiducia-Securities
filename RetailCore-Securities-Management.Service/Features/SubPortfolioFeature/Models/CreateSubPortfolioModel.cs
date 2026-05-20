using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class CreateSubPortfolioModel : IValidatableObject
    {
        [Required(ErrorMessage = "Name is required")]
        public string SubPortfolioName { get; set; }

        [Required(ErrorMessage = "Code is required")]
        public string SubPortfolioCode { get; set; }

        [Required(ErrorMessage = "Classification is required")]
        public Portfolio_Type_Category PortfolioCategory { get; set; }

        [Required(ErrorMessage = "Currency is required")]
        public string SubPortfolioCurrency { get; set; }

        public SubPortfolioStatus Status { get; set; } = SubPortfolioStatus.Active;
        public string Description { get; set; }
        public bool SaveAsDraft { get; set; } = false;
        public string RequestId { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var results = new List<ValidationResult>();

            // Validate Classification is one of the allowed values
            if (PortfolioCategory != Portfolio_Type_Category.FVPL &&
                PortfolioCategory != Portfolio_Type_Category.FVOCI &&
                PortfolioCategory != Portfolio_Type_Category.CustomerTrade &&
                PortfolioCategory != Portfolio_Type_Category.Amortized_Cost)
            {
                results.Add(new ValidationResult(
                    "Classification must be FVPL, FVOCI, or HTM (Amortized_Cost)",
                    new[] { nameof(PortfolioCategory) }));
            }

            // Validate Code format (alphanumeric and underscore/hyphen)
            if (!string.IsNullOrWhiteSpace(SubPortfolioCode) && 
                !System.Text.RegularExpressions.Regex.IsMatch(SubPortfolioCode, @"^[A-Za-z0-9_-]+$"))
            {
                results.Add(new ValidationResult(
                    "Code must contain only alphanumeric characters, underscores, or hyphens",
                    new[] { nameof(SubPortfolioCode) }));
            }

            return results;
        }
    }
}

