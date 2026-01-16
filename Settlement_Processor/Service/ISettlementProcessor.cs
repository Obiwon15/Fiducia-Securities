using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Settlement_Processor.Service
{
    public interface ISettlementProcessor
    {
        Task ProcessAsync(EocRequestModel? model = null);
    }
}
