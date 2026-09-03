using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models
{
    public class VerifyCustomerTradeGLMappingModel
    {
        public Security_Category SecurityCategory { get; set; }
        public Guid? Id { get; set; }
    }
}
