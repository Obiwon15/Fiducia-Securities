using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Util
{
    public interface IClientInfoService
    {
        string IpAddress { get; }
        string UserAgent { get; }
    }
}
