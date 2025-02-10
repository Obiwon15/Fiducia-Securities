using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.NotificationFeature.Model
{
    public class NewNotificationModel
    {
        public string medium { get; set; }
        public string recipient { get; set; }
        public string templateCode { get; set; }
        public string subject { get; set; }
        public string body { get; set; }
        public string service { get; set; }
        public Data data { get; set; }
        public Meta meta { get; set; }
    }

    public class Data
    {
        public string accountOfficerName { get; set; }
        public string customerName { get; set; }
        public string gracePeriodExpiryDate { get; set; }
    }

    public class Meta
    {
        public string team { get; set; }
        public Sender sender { get; set; }
    }

    public class Sender
    {
        public string email { get; set; }
        public string name { get; set; }
    }
}
