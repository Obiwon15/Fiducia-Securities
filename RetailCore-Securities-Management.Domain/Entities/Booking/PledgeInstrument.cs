using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class PledgeInstrument : BaseEntity
    {
        public Guid SecurityBookingId { get; set; }
        public Guid RequestId { get; set; }
        public string SecurityName { get; set; }
        public string SecurityCode { get; set; }
        public BookingType BookingType { get; set; }

        public Guid ProductId { get; set; }

        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
        public Portfolio_Sub Portfolio_Type_Sub_Category { get; set; }

        #region for coutner party
        public string CounterPartyId { get; set; }
        public string CounterPartyName { get; set; }
        #endregion

        #region for customers
        public Guid? CustomerPortfolioId { get; set; }
        public Guid? SubAccountId { get; set; }
        #endregion


        public decimal FaceValue { get; set; }  
       
      
        public string Narration { get; set; }
    }
}
