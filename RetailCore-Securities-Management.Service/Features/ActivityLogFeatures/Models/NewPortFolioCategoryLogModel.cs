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
        public Guid? PortfolioCategoryId{ get; set; }
    }
}
