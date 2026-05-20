using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class UpdateSubPortfolioModel : IValidatableObject
    {
        [Required(ErrorMessage = "Name is required")]
        [StringLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
        public string SubPortfolioName { get; set; }

        [Required(ErrorMessage = "Code is required")]
        [StringLength(50, ErrorMessage = "Code cannot exceed 50 characters")]
        public string SubPortfolioCode { get; set; }

        [Required(ErrorMessage = "Classification is required")]
        public Portfolio_Type_Category PortfolioCategory { get; set; }

        public SubPortfolioStatus Status { get; set; }

        [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters")]
        public string Description { get; set; }

        public bool SaveAsDraft { get; set; } = false;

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

            // Validate Code format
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

