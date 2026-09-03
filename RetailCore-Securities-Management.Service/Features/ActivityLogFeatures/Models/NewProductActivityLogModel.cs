using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models
{
    public class NewProductActivityLogModel
    {
        [Required(ErrorMessage = "Please enter a description")]
        public string Description { get; set; } = string.Empty;
        public Guid? ProductRequestId { get; set; }
        public Guid? ProductId { get; set; }
        public string InitiatorName { get; set; }
        public string InitiatorId { get; set; }
    }
}
