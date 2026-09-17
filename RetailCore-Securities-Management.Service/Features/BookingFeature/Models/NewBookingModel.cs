using LinqToExcel.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Exceptions;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class NewBookingModel : IValidatableObject
    {
        public Guid? ProductId { get; set; }
        public string GroupIdentifier { get; set; }
        public ProductType? ProductType { get; set; }
        public BookingTransactionType BookingTransactionType { get; set; }
        public BookingType? BookingType { get; set; }
        public Portfolio_Type_Category? Portfolio_Type_Category { get; set; }
        public Portfolio_Sub? Portfolio_Type_Sub_Category { get; set; }
        public DateOnly? TradeDate { get; set; }
        public DateOnly? ValueDate { get; set; }
        public string Depository { get; set; }
        public decimal? FaceValue { get; set; }
        public decimal? Price { get; set; }
        public string Narration { get; set; }
        public decimal? Consideration { get; set; }
        public decimal? BuyConsideration { get; set; }
        public decimal? SellConsideration { get; set; }
        public string BuyCounterParty { get; set; }
        public string SellCounterParty { get; set; }
        public decimal? BuyPrice { get; set; }
        public decimal? SellPrice { get; set; } 
        public decimal? BuyYield { get; set; }
        public decimal? SellYield { get; set; }
        public decimal? NetSettlement { get; set; }
        public decimal? BuyDiscountRate { get; set; }
        public decimal? SellDiscountRate { get; set; }
        public int? Tenor { get; set; }
        public decimal? Rate { get; set; }
        public int? HoldingPeriod { get; set; }
        public decimal? CommissionRate { get; set; }
        public string ApplyCommission { get; set; }
        public string ApplyFmdqCharge { get; set; }
        public string ApplySecAndFmdqCharge { get; set; }
        public string ApplyCustodyFee { get; set; }
        public decimal BookValue { get; set; }
        public decimal WeightedAverage { get; set; }
        public decimal Premium { get; set; }
        public decimal Discount { get; set; }
        #region for customers
        public Guid? CustomerPortfolioId { get; set; }
        public Guid? SubAccountId { get; set; }
        public Guid? SubPortfolioId { get; set; }
        #endregion
        public string CustomerAccountNo { get; set; }

        #region for coutner party
        public string CounterPartyId { get; set; }
        public string CounterPartyName { get; set; }
        #endregion


        //for sell
        public decimal? FMDQCharge { get; set; }
        public decimal? CustodyFee { get; set; }
        public decimal? WithHoldingTax { get; set; }

        //temp fields
        public string Issuer { get; set; }
        public decimal? Yield { get; set; }
        public decimal? DirtyPrice { get; set; }
        public decimal? AccruedInterest { get; set; }
        public DateOnly? LastCouponDate { get; set; }
        public DateOnly? NextCouponDate { get; set; }

        public decimal? DiscountRate { get; set; }
        public decimal? DiscountValue { get; set; }

        //solo trade
        public decimal? Commission { get; set; }
        public decimal? SecAndFMDQCharge { get; set; }

        public bool IsDraft { get; set; }
        public Guid? RequestId { get; set; }
        public TradeDirection? TradeDirection { get; set; }
        public DateOnly? FirstCouponDate { get; set; }
        public string SecurityCode { get; set; }
        public string CounterParty { get; set; }
        public string CustomerPortfolioCode { get; set; }

        // Custody Charge Info
        public decimal CustodyCharge { get; set; }

        public decimal CustodyChargeRate { get; set; }  
        public bool TakeCustodyCharge { get; set; }
        public List<CustodyChargeObject> CustodyChargeObjects { get; set; } = new List<CustodyChargeObject>();
        // Bulk upload tracking
        public Guid? BulkUploadId { get; set; }
        public int? BulkUploadSequence { get; set; }
        public int? BulkUploadTotalCount { get; set; }

        /// <summary>
        /// CASA customer interest-bearing BUY/SELL per Doc 2.
        /// Routed through CustomerTradeService instead of legacy treasury short-sale logic.
        /// </summary>
        public bool IsCasaInterestBearingCustomerTrade()
            => BookingType == Domain.Entities.Booking.BookingType.Customer
            && ProductType == Domain.Entities.ProductType.InterestBearing
            && (BookingTransactionType == BookingTransactionType.Buy
                || BookingTransactionType == BookingTransactionType.Sell);

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var result = new List<ValidationResult>();

            if (!IsDraft)
            {
                if (ProductType is null)
                {
                    result.Add(new ValidationResult("Product Type is required", new[] { nameof(ProductType) }));
                }

                // AMC (Amortised Cost / Held-to-Maturity) instruments are held to maturity and are
                // never eligible for sale — applies to both Counterparty and Customer transactions.
                if (BookingTransactionType == BookingTransactionType.Sell
                    && Portfolio_Type_Category == Domain.Common.Portfolio_Type_Category.Amortized_Cost)
                {
                    result.Add(new ValidationResult(
                        "Sell is not allowed for AMC (Amortised Cost / Held-to-Maturity) instruments.",
                        new[] { nameof(Portfolio_Type_Category) }));
                }

                if (BookingTransactionType == BookingTransactionType.Sell
                    && BookingType == Domain.Entities.Booking.BookingType.Customer
                    && !IsCasaInterestBearingCustomerTrade())
                {
                    if (FMDQCharge == null)
                    {
                        result.Add(new ValidationResult("FMDQ Charge is required for Sell Transaction", new[] { nameof(FMDQCharge) }));
                    }
                    if (CustodyFee == null)
                    {
                        result.Add(new ValidationResult("Custody Fee is required for Sell Transaction", new[] { nameof(CustodyFee) }));
                    }
                    if (WithHoldingTax == null)
                    {
                        result.Add(new ValidationResult("WithHolding Tax is required for Sell Transaction", new[] { nameof(WithHoldingTax) }));
                    }
                }

                if ((BookingTransactionType == BookingTransactionType.Buy || BookingTransactionType == BookingTransactionType.Sell)
                    && !IsCasaInterestBearingCustomerTrade())
                {
                    if (TradeDate is null)
                    {
                        result.Add(new ValidationResult("Trade Date is required", new[] { nameof(TradeDate) }));
                    }

                    if (ValueDate is null)
                    {
                        result.Add(new ValidationResult("Value Date is required", new[] { nameof(ValueDate) }));
                    }

                    if (FaceValue is null)
                    {
                        result.Add(new ValidationResult("Face Value is required", new[] { nameof(FaceValue) }));
                    }

                    if (Consideration is null)
                    {
                        result.Add(new ValidationResult("Consideration is required", new[] { nameof(Consideration) }));
                    }

                    if (ProductType is null)
                    {
                        result.Add(new ValidationResult("Product Type is required", new[] { nameof(ProductType) }));
                    }
                }

                if (IsCasaInterestBearingCustomerTrade())
                {
                    if (ProductId is null)
                        result.Add(new ValidationResult("Product is required", new[] { nameof(ProductId) }));

                    if (TradeDate is null)
                        result.Add(new ValidationResult("Trade Date is required", new[] { nameof(TradeDate) }));

                    if (ValueDate is null)
                        result.Add(new ValidationResult("Value Date is required", new[] { nameof(ValueDate) }));

                    if (FaceValue is null || FaceValue <= 0)
                        result.Add(new ValidationResult("Face Value is required", new[] { nameof(FaceValue) }));

                    if (Price is null || Price <= 0)
                        result.Add(new ValidationResult("Clean price is required", new[] { nameof(Price) }));

                    if (BookingTransactionType == BookingTransactionType.Buy && SubPortfolioId is null)
                        result.Add(new ValidationResult("Treasury sub-portfolio is required for customer BUY", new[] { nameof(SubPortfolioId) }));

                    if (BookingTransactionType == BookingTransactionType.Sell && SubPortfolioId is null)
                        result.Add(new ValidationResult("Treasury sub-portfolio is required for customer SELL", new[] { nameof(SubPortfolioId) }));

                    // Account Number is mandatory for all CASA customer trades.
                    // The field is pre-populated by the service with the sub-account's default account;
                    // the trader may override it. Validation is skipped for drafts because the service
                    // populates the account before a draft is saved.
                    if (!IsDraft && string.IsNullOrWhiteSpace(CustomerAccountNo))
                        result.Add(new ValidationResult(
                            "Account Number is required for customer trade",
                            new[] { nameof(CustomerAccountNo) }));
                }


                if (BookingType == Domain.Entities.Booking.BookingType.Customer && !IsCasaInterestBearingCustomerTrade())
                {
                    if (CustomerPortfolioId is null)
                        result.Add(new ValidationResult("Customer PortfolioId is requred for customer booking", new[] { nameof(CustomerPortfolioId) }));


                    if (SubAccountId is null)
                        result.Add(new ValidationResult("Sub account is required for customer booking", new[] { nameof(SubAccountId) }));
                }

                if (BookingType == Domain.Entities.Booking.BookingType.Customer && IsCasaInterestBearingCustomerTrade())
                {
                    if (CustomerPortfolioId is null)
                        result.Add(new ValidationResult("Customer PortfolioId is required for customer trade", new[] { nameof(CustomerPortfolioId) }));

                    if (SubAccountId is null)
                        result.Add(new ValidationResult("Sub account is required for customer trade", new[] { nameof(SubAccountId) }));
                }

                if (BookingType == Domain.Entities.Booking.BookingType.CouterParty)
                {
                    if (string.IsNullOrEmpty(CounterPartyId))
                        result.Add(new ValidationResult("Counter partyId is required", new[] { nameof(CounterPartyId) }));

                    if (Portfolio_Type_Category is null)
                        result.Add(new ValidationResult("Portfolio Type Category is required", new[] { nameof(Portfolio_Type_Category) }));

                    if (Portfolio_Type_Sub_Category is null)
                        result.Add(new ValidationResult("Portfolio sub category is required", new[] { nameof(Portfolio_Type_Sub_Category) }));


                }


                if (BookingTransactionType == BookingTransactionType.Pledge)
                {
                    if (string.IsNullOrEmpty(Narration))
                    {
                        result.Add(new ValidationResult("Narration is required", new[] { nameof(Narration) }));
                    }

                    if (FaceValue is null)
                    {
                        result.Add(new ValidationResult("Face Value is required", new[] { nameof(FaceValue) }));
                    }


                }

                if (BookingTransactionType == BookingTransactionType.SoloTrade)
                {

                    if (ProductType == Domain.Entities.ProductType.NonInterestBearing)
                    {
                        if (Yield is null)
                        {
                            result.Add(new ValidationResult("Yield is required", new[] { nameof(Yield) }));
                        }
                    }
                }

                if (TakeCustodyCharge)
                {
                    if (!CustodyChargeObjects.Any())
                    {
                        result.Add(new ValidationResult("Custody charges cannot be empty"));
                    }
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

    public class BookingModelDetails : NewBookingModel
    {
        public Guid Id { get; set; }
        //computed
        // public decimal DirtyPrice { get; set; }
        //  public decimal AccruedInterest { get; set; }
        //  public decimal Yield { get; set; }
    }

    public class CustodyChargeObject
    {
        public int HoldingPeriod { get; set; }
        public decimal Charge { get; set; }

    }
}
