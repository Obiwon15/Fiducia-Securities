using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Models;

namespace Securities_Amortization.Services
{
    public interface IAmortizationService
    {
        Task ProcessAmortization(EocRequestModel model);
    }
}
