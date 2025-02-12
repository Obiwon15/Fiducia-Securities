using Microsoft.VisualBasic;
using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductFeature.Models
{
    public class NewProductModel : IValidatableObject
    {
        public Guid? RequestId { get; set; }
        public string Issuer { get; set; }
        public string ProductName { get; set; }
        public string InstrumentName { get; set; }
        public string ISIN { get; set; }

        public string BloombergRefNo { get; set; }
        public string Description { get; set; }
        public string Currency { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? MaturityDate { get; set; }
        public DateTime? FirstSettlementDate { get; set; }


        #region specific to interest bearing
        public decimal? CouponRate { get; set; }
        public CouponFrequency? CouponFrequency { get; set; }
        public DateTime? FirstCouponDate { get; set; }
        public DateTime? NextCouponDate { get; set; }
        public decimal? WithouholdingTax { get; set; }
        #endregion
        public ProductType ProductType { get; set; }
        public CountBasis CountBasis { get; set; }

        public bool IsDraft { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {

            if(IssueDate is null)
            {
                yield return new ValidationResult("Issue date is required");
            }

            if(MaturityDate is null)
            {
                yield return new ValidationResult("Maturity date is required");
            }

            if(FirstSettlementDate is null)
            {
                yield return new ValidationResult("First settlement date is required");
            }

            if(ProductType== ProductType.InterestBearing)
            {
                if (CouponRate is null)
                    yield return new ValidationResult("Coupon date is required");

                if (CouponFrequency is null)
                    yield return new ValidationResult("Coupon frequency is required");

                if (FirstCouponDate is null)
                    yield return new ValidationResult("First Coupon date is required");

                if (NextCouponDate is null)
                    yield return new ValidationResult("Next Coupon date is required");

            }

            if (IssueDate > MaturityDate)
            {
                yield return new ValidationResult("Issue date cannot be greater than maturity date");
            }
            if (IssueDate > FirstSettlementDate)
            {
                yield return new ValidationResult("Issue date cannot be greater than first settlement date");
            }
            if (MaturityDate < FirstSettlementDate)
            {
                yield return new ValidationResult("Maturity date cannot be less than first settlement date");
            }
        }
       
    }
}