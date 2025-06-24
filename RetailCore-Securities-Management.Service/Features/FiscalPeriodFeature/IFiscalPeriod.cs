using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature
{
    public interface IFiscalPeriod
    {
        Task<IsHolidayResponseModel> isFiscalPeriodHoliday(DateTime date, string token);
    }
}
