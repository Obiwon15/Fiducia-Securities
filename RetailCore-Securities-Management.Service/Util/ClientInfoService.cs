using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Util
{
    public class ClientInfoService : IClientInfoService
    {
        public string IpAddress { get; private set; }

        public string UserAgent { get; private set; }

        public void Update(string ipAddress, string userAgent)
        {
            IpAddress = ipAddress;
            UserAgent = userAgent;
        }
    }
}
