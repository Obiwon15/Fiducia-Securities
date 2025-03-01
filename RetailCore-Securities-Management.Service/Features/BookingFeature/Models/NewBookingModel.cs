using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
   public class NewBookingModel
    {
        public Guid? ProductId { get; set; }
        public BookingType? BookingType { get; set; }
        public Portfolio_Type_Category? Portfolio_Type_Category { get; set; }
        public Portfolio_Type_Sub_Category? Portfolio_Type_Sub_Category { get; set; }
        public DateOnly? TradeDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public string Depository { get; set; }
        public decimal FaceValue { get; set; }
        public decimal? Price { get; set; }
        public string Narration { get; set; }
        public decimal Consideration { get; set; }

        #region for customers
        public Guid? CustomerPortfolioId { get; set; }
        public Guid? SubAccountId { get; set; }
        #endregion


        #region for coutner party
        public string CounterPartyId { get; set; }
        public string CounterPartyName { get; set; }
        #endregion

        public bool IsDraft { get; set; }
        public Guid? RequestId { get; set; }
    }

    public class BookingModelDetails:NewBookingModel
    {
        public Guid Id { get; set; }
        //computed
        public decimal DirtyPrice { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal Yield { get; set; }
    }
}
