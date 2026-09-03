using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    /// <summary>
    /// Aggregated portfolio position for a sub-portfolio and instrument
    /// </summary>
    public class PortfolioPositionModel
    {
        public Guid SubPortfolioId { get; set; }
        public Guid ProductId { get; set; }
        public string ProductName { get; set; }
        public decimal TotalFaceValue { get; set; }
        public decimal TotalBookValue { get; set; }
        public decimal TotalPremiumRemaining { get; set; }
        public decimal TotalDiscountRemaining { get; set; }

        /// <summary>
        /// Weighted Average Cost percentage (BookValue / FaceValue × 100)
        /// </summary>
        public decimal WAC { get; set; }
    }
}
