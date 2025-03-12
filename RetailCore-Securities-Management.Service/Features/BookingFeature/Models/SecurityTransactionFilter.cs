using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
   public class SecurityTransactionFilter: BaseFilter
    {
        public Guid? PortfolioId { get; set; }
        public string CustomerId { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
    }
}
