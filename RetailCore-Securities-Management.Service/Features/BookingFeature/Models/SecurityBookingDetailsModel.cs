using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class SecurityBookingDetailsModel
    {
        public Guid Id { get; set; }
        public Guid? SecurityBookingRequestId { get; set; }
        public Guid ProductId { get; set; }
        public BookingType BookingType { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
        public Portfolio_Sub Portfolio_Type_Sub_Category { get; set; }
        public DateOnly TradeDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public string Depository { get; set; }
        public decimal FaceValue { get; set; }
        public decimal Price { get; set; }
        public string Narration { get; set; }
        public decimal Consideration { get; set; }
        public Guid? CustomerPortfolioId { get; set; }
        public Guid? SubAccountId { get; set; }
        public string CounterPartyId { get; set; }
        public string CounterPartyName { get; set; }

        public decimal? DiscountRate { get; set; }
        public decimal? DiscountValue { get; set; }

    }
}
