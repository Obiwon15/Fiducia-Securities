using Securities_Revaluation_Job.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities_Revaluation_Job.Services
{
    public interface IMarkToMarketProcessor { Task<List<MarkToMarketValuationDto>> ProcessAsync(); }
    public interface IMarkToMarketTriggerService { Task<bool> ShouldRunAsync(); }
    public interface IMarkToMarketValidationService { Task<bool> IsValidatedAsync(); }
    public interface IMarkToMarketValuer { Task ApplyValuationsAsync(List<MarkToMarketValuationDto> data); }
}
