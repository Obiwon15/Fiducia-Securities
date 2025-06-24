using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class FiscalPeriodHolidayModel
    {

        [DefaultValue("2024-01-15")]
        public string date { get; set; }
    }

    public class IsHolidayDataContent
    {
        public string date { get; set; }
        public string next_business_day { get; set; }
        public bool is_holiday { get; set; }
        public bool is_business_day { get; set; }
        public bool is_weekend { get; set; }
        public bool is_grace_period { get; set; }
        public string fiscal_period_code { get; set; }
        public bool is_within_current_fiscal { get; set; }
        public object week_ends { get; set; }
        public object week_begins { get; set; }
    }

    public class IsHolidayResponseModel
    {
        public bool success { get; set; }
        public IsHolidayDataContent data { get; set; }
    }
}
