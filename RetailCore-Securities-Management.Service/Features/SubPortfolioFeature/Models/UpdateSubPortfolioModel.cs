using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class UpdateSubPortfolioModel : IValidatableObject
    {
        [Required(ErrorMessage = "Name is required")]
        [StringLength(200, ErrorMessage = "Name cannot exceed 200 characters")]
        public string Name { get; set; }

        [Required(ErrorMessage = "Code is required")]
        [StringLength(50, ErrorMessage = "Code cannot exceed 50 characters")]
        public string Code { get; set; }

        [Required(ErrorMessage = "Classification is required")]
        public Portfolio_Type_Category Classification { get; set; }

        public SubPortfolioStatus Status { get; set; }

        [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters")]
        public string Description { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var results = new List<ValidationResult>();

            // Validate Classification is one of the allowed values
            if (Classification != Portfolio_Type_Category.FVPL &&
                Classification != Portfolio_Type_Category.FVOCI &&
                Classification != Portfolio_Type_Category.Amortized_Cost)
            {
                results.Add(new ValidationResult(
                    "Classification must be FVPL, FVOCI, or HTM (Amortized_Cost)",
                    new[] { nameof(Classification) }));
            }

            // Validate Code format
            if (!string.IsNullOrWhiteSpace(Code) && 
                !System.Text.RegularExpressions.Regex.IsMatch(Code, @"^[A-Za-z0-9_-]+$"))
            {
                results.Add(new ValidationResult(
                    "Code must contain only alphanumeric characters, underscores, or hyphens",
                    new[] { nameof(Code) }));
            }

            return results;
        }
    }
}

