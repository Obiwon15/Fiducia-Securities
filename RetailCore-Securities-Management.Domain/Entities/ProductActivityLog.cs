using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class ProductActivityLog : BaseEntity
    {
        public string Description { get; set; } = string.Empty;
        public Guid? ProductRequestId { get; set; }
        public ProductRequest ProductRequest { get; set; }
        public Product Product { get; set; }
        public Guid? ProductId { get; set; }
    }
}
