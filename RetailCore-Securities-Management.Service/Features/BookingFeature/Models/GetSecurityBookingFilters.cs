using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class GetSecurityBookingFilters: BaseFilter
    {
      
        public int? FilterParam { get; set; }
        public string Filter_by { get; set; }
        public ProductState[] Status_In { get; set; }
        public Portfolio_Sub[] Sub_Category_In { get; set; }
        public Portfolio_Type_Category[] Portfolio_Category_In { get; set; }
        public Guid? SubPortfolioId { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        public ProductType? ProductType { get; set; }
        [DefaultValue(false)]
        public bool DownloadAsCsv { get; set; } = false;

    }

    public class GetSecurityMaturityBookingFilters : BaseFilter
    {

        public int? FilterParam { get; set; }
        public string Filter_by { get; set; }
        public Security_Category[] Sub_Category_In { get; set; }
        public Portfolio_Type_Category[] Category_In { get; set; }
        public DateOnly? Start_Date { get; set; }
        public DateOnly? End_Date { get; set; }

    }

    public class GetSecurityTransactionFilters : BaseFilter
    {

        public int? FilterParam { get; set; }
        public string Filter_by { get; set; }
        public Portfolio_Sub[] Sub_Category_In { get; set; }
        public Portfolio_Type_Category[] Category_In { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        [DefaultValue(false)]
        public bool DownloadAsCsv { get; set; } = false;

    }
}
