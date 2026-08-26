using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models
{
    public class NewPortFolioCategoryLogModel
    {
        [Required(ErrorMessage = "Please enter a description")]
        public string Description { get; set; } = string.Empty;
        public Guid? PortfolioCategoryRequestId { get; set; }
        public Guid? PortfolioCategoryId { get; set; }
        public Guid? CustomerPortfolioId { get; set; }
        public Guid? CustomerPortfolioRequestId { get; set; }
        public Guid? SubPortfolioId { get; set; }
        public Guid? SubPortfolioRequestId { get; set; }
        public Guid? SecurityBookingId { get; set; }
        public Guid? SecurityBookingRequestId { get; set; } // new
        public string InitiatorName { get; set; }
        public string InitiatorId { get; set; }
    }
}
