using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class AuditEnvNames
    {
        public static Modules InvestmentManagement = new Modules { MicroService = "Investment Management", ModuleId = "investment-mgt" };
        public static Modules EOCProcessing = new Modules { MicroService = "EOC Processing", ModuleId = "eoc-processing" };
        public static Modules ChargesManagement = new Modules { MicroService = "Charges Management", ModuleId = "charges-mgt" };
        public static Modules Customer360 = new Modules { MicroService = "Customer 360", ModuleId = "customer-360" };
        public static Modules SecurityConfig = new Modules { MicroService = "Security Configuration", ModuleId = "security-config" };
        public static Modules ProductFactory = new Modules { MicroService = "Product Factory", ModuleId = "product-factory" };
    }

    public class Modules
    {
        public string MicroService { get; set; }
        public string ModuleId { get; set; }
    }
}
