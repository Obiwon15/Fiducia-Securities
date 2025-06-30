using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Entities;

namespace RetailCore_Securities_Management.Infrastructure.Data
{
    public interface IEodRepository
    {
        IEnumerable<SecurityAmortization> GetSecurityAmortizations();
        int InsertAmortization(DateTime eocDate);
        Task<int> AddSecurityAmortizationProcessing(SecurityAmortizationProcessing amortizationProcessing);
    }
}
