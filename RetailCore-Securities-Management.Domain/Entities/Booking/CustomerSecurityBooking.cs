using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class CustomerSecurityBooking:BaseEntity
    {
        public Guid SecurityBookingId { get; set; }
        public virtual SecurityBooking SecurityBooking { get; set; }

        public decimal Position { get; set; }

        public CustomerPortfolio CustomerPortfolio { get; set; }
        public Guid CustomerPortfolioId { get; set; }
    }
}
