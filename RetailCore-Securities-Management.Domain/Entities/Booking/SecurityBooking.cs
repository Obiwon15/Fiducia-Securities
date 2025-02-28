using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class SecurityBooking:BaseEntity
    {
        public Guid ProductId { get; set; }
        public BookingType BookingType { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
        public Portfolio_Type_Sub_Category Portfolio_Type_Sub_Category { get; set; }
        public DateOnly TradeDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public string Depository { get; set; }
        public decimal FaceValue { get; set; }
        public decimal Price { get; set; }
        public string Narration { get; set; }
        public decimal Consideration { get; set; }

#region for customers
        public Guid? CustomerPortfolioId { get; set; }
        public Guid? SubAccountId { get; set; }
#endregion
        //for coutner party
        public string CounterPartyId { get; set; }
        public string CounterPartyName { get; set; }


        public decimal Position { get; set; }

        //computed
        public decimal DirtyPrice { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal Yield { get; set; }
    }

    public enum BookingType
    {
        CouterParty=0,
        Customer =1
    }

    public enum BookingTransactionType
    {
        Buy=0,
        Sell=1,
    }
}
