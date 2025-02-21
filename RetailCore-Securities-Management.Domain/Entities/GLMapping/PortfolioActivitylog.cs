using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.GLMapping
{
    public class PortfolioActivitylog:BaseEntity
    {
        public string Description { get; set; } = string.Empty;
        public Guid? PortfolioCategoryRequestId { get; set; }
        public PortfolioCategoryRequest PortfolioCategoryRequest { get; set; }
        public PortfolioCategory PortfolioCategory { get; set; }
        public Guid? PortfolioCategoryId { get; set; }
    }
}
