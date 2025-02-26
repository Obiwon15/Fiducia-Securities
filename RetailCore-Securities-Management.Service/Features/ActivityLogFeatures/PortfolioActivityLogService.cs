using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public class PortfolioActivityLogService : IPortfolioActivityLogService
    {
        private readonly IGenericRepository<PortfolioActivitylog> _repo;
        public PortfolioActivityLogService(IGenericRepository<PortfolioActivitylog> repo)
        {
            _repo = repo;
        }
        public async Task AddLog(NewPortFolioCategoryLogModel model)
        {
            PortfolioActivitylog log = new PortfolioActivitylog();
            log.Description = model.Description;
            log.PortfolioCategoryId = model.PortfolioCategoryId;
            log.PortfolioCategoryRequestId = model.PortfolioCategoryRequestId;
            await _repo.AddAsync(log);
        }

        public async Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogbyPortfolioCategoryId(Guid portfolioCategoryId)
        {
            var records = await _repo.GetAllQueryable(c => c.PortfolioCategoryId == portfolioCategoryId, null, null);

            var count = records.Count();

            var pagedData = records.GetPaginatedReponseAsync(1, count);

            return new PagedResponse<IReadOnlyList<PortfolioActivitylog>>("Success", pagedData, count, 1, count);
        }

        public async Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogbyRequestId(Guid requestId)
        {
            var records = await _repo.GetAllQueryable(c => c.PortfolioCategoryRequestId == requestId, null, null);

            var count = records.Count();

            var pagedData = records.GetPaginatedReponseAsync(1, count);

            return new PagedResponse<IReadOnlyList<PortfolioActivitylog>>("Success", pagedData, count, 1, count);
        }
    }
}
