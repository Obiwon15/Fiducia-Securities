using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Util
{
    public static class DateExtensions
    {
        public static DateTime StartofDay(this DateTime Start_Date)
        {
            var from = new DateTime(Start_Date.Year, Start_Date.Month, Start_Date.Day, 0, 0, 0, DateTimeKind.Utc);
            return from;

        }

        public static DateTime EndofDay(this DateTime End_Date)
        {
            var from = new DateTime(End_Date.Year, End_Date.Month, End_Date.Day, 23, 59, 59, DateTimeKind.Utc);
            return from;

        }
    }
}
