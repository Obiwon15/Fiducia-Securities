using Microsoft.VisualBasic;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Exceptions;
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
        public Security_Category? InterestBearingInstrumentType { get; set; }
        public string ISIN { get; set; }

        public string BloombergRefNo { get; set; }
        public string Description { get; set; }
        public string Currency { get; set; }
        public DateOnly? IssueDate { get; set; }
        public DateOnly? MaturityDate { get; set; }
        public DateOnly? FirstSettlementDate { get; set; }


        #region specific to interest bearing
        public decimal? CouponRate { get; set; }
        public SecurityPurchaseIntervals? CouponFrequency { get; set; }
        public DateOnly? LastCouponDate { get; set; }
        public DateOnly? NextCouponDate { get; set; }
        public decimal? WithouholdingTax { get; set; }
        #endregion
        public ProductType ProductType { get; set; }
        public CountBasis? CountBasis { get; set; }
        public string Depository { get; set; }

        public bool IsDraft { get; set; }
        public Guid SecAndFmdqCharge { get; set; }
        public Guid Commsission { get; set; }
        public Guid fmdqCharge { get; set; }
        public Guid custodyCharge { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var result = new List<ValidationResult>();
            if (!IsDraft)
            {
                if (IssueDate is null)
                {
                    result.Add(new ValidationResult("Issue date is required", new[] { nameof(IssueDate) }));
                }

                if (MaturityDate is null)
                {
                    result.Add(new ValidationResult("Maturity date is required", new[] { nameof(MaturityDate) }));
                }

                if (FirstSettlementDate is null)
                {
                    result.Add(new ValidationResult("First settlement date is required", new[] { nameof(FirstSettlementDate) }));
                }
                              

                if(CountBasis is null)
                {
                    result.Add(new ValidationResult("Day count basis is required", new[] { nameof(CountBasis ) }));
                }


                if (ProductType == ProductType.InterestBearing)
                {
                    if (CouponRate is null)
                        result.Add(new ValidationResult("Coupon rate is required", new[] { nameof(CouponRate) }));

                    if (CouponFrequency is null)
                        result.Add(new ValidationResult("Coupon frequency is required", new[] { nameof(CouponFrequency) }));

                    if (LastCouponDate is null)
                        result.Add(new ValidationResult("Last coupon date is required", new[] { nameof(LastCouponDate) }));

                    if (NextCouponDate is null)
                        result.Add(new ValidationResult("Next coupon date is required", new[] { nameof(NextCouponDate) }));

                    if (InterestBearingInstrumentType is null)
                        result.Add(new ValidationResult("Instrument bearing type is required", new[] { nameof(InterestBearingInstrumentType) }));
                    
                }

                if (IssueDate > MaturityDate)
                {
                    result.Add(new ValidationResult("Issue date cannot be greater than maturity date", new[] { nameof(IssueDate), nameof(MaturityDate) }));
                }
                if (IssueDate > FirstSettlementDate)
                {
                    result.Add(new ValidationResult("Issue date cannot be greater than first settlement date", new[] { nameof(IssueDate), nameof(FirstSettlementDate) }));
                }
                if (MaturityDate < FirstSettlementDate)
                {
                    result.Add(new ValidationResult("Maturity date cannot be less than first settlement date", new[] { nameof(MaturityDate), nameof(FirstSettlementDate) }));
                }
            }

            if (result.Any())
            {
                var errorModel = new ValidationModel()
                {
                    Errors = result
                };
                throw new ModelException(errorModel);
            }

               return result;
        }
       
    }

    public  class ProductDetailsModel:NewProductModel
    {
        public Guid? ProductId { get; set; }
        public string SecurityName { get; set; }
        public string SecurityCode { get; set; }
    }
}