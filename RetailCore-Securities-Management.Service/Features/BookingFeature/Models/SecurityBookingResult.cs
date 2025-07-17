using RetailCore_Securities_Management.Domain.Entities.Booking;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class SecurityBookingResult
    {
        public IReadOnlyList<IBISecurity> Records { get; set; }
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public string CsvContent { get; set; } // Optional CSV
    }

}
