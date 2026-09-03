using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Entities;

namespace RetailCore_Securities_Management.Infrastructure.Data
{
    public class DailyAmortizationInput
    {
        public decimal FaceValue { get; set; }
        public decimal OpeningBookValue { get; set; }
        public decimal CouponRate { get; set; }
        public decimal PortfolioEIR { get; set; }
        public CountBasis DayCountBasis { get; set; }
    }

    public interface IEodRepository
    {
        IEnumerable<SecurityAmortization> GetSecurityAmortizations();
        int InsertAmortization(DateTime eocDate);

        /// <summary>
        /// Fetches the amortization working-set directly from source tables for a given EOC date
        /// without writing to or reading from the SecurityAmortization staging table.
        /// </summary>
        IEnumerable<SecurityAmortization> GetSecurityAmortizationData(DateTime eocDate);

        Task<int> AddSecurityAmortizationProcessing(SecurityAmortizationProcessing amortizationProcessing);
        Task<DailyAmortizationInput?> GetDailyAmortizationInput(string securityCode);
    }
}
