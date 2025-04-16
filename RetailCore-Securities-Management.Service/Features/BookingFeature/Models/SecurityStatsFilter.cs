using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class SecurityStatsFilter
    {
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
    }
}
