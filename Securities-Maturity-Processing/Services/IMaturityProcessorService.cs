using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities_Maturity_Processing.Services
{
    public interface IMaturityProcessorService
    {
        Task<string> ProcessMaturingSecuritiesAsync(EocRequestModel model);
    }
}
