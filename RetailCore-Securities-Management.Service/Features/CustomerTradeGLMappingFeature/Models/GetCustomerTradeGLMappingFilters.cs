using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models
{
    public class GetCustomerTradeGLMappingFilters : BaseFilter
    {
        public string Filter_by { get; set; }
        public RequestStatus[] Status_In { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        public Guid? SubPortfolioId { get; set; }
        public Security_Category? SecurityCategory { get; set; }
    }
}
