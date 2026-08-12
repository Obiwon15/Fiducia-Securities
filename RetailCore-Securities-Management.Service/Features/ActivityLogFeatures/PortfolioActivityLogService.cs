using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public class PortfolioActivityLogService : IPortfolioActivityLogService
    {
        private readonly IGenericRepository<PortfolioActivitylog> _repo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<CustomerPortfolio> _customerPortfolioRepo;
        private readonly IGenericRepository<SubPortfolioRequest> _subPortfolioRequestRepo;

        public PortfolioActivityLogService(
            IGenericRepository<PortfolioActivitylog> repo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<CustomerPortfolio> customerPortfolioRepo,
            IGenericRepository<SubPortfolioRequest> subPortfolioRequestRepo)
        {
            _repo = repo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _customerPortfolioRepo = customerPortfolioRepo;
            _subPortfolioRequestRepo = subPortfolioRequestRepo;
        }

        public async Task AddLog(NewPortFolioCategoryLogModel model)
        {
            var log = new PortfolioActivitylog
            {
                Description = model.Description,
                PortfolioCategoryId = model.PortfolioCategoryId,
                PortfolioCategoryRequestId = model.PortfolioCategoryRequestId,
                CustomerPortfolioId = model.CustomerPortfolioId,
                CustomerPortfolioRequestId = model.CustomerPortfolioRequestId,
                SubPortfolioId = model.SubPortfolioId,
                SubPortfolioRequestId = model.SubPortfolioRequestId,
                Created_By = model.InitiatorName,
                Created_By_Id = model.InitiatorId
            };
            await _repo.AddAsync(log);
        }

        public async Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogbyPortfolioCategoryId(Guid portfolioCategoryId)
        {
            var records = await _repo.GetAllQueryable(c => c.PortfolioCategoryId == portfolioCategoryId || c.PortfolioCategoryRequestId == portfolioCategoryId, null, null);
            var count = records.Count();

            if (count == 0)
            {
                var category = await _portfolioCategoryRepo.GetBy(c => c.Id == portfolioCategoryId || c.PortfolioRequestId == portfolioCategoryId);
                if (category != null)
                {
                    records = await _repo.GetAllQueryable(c => c.PortfolioCategoryId == category.Id || c.PortfolioCategoryRequestId == category.PortfolioRequestId, null, null);
                    count = records.Count();
                }
            }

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

        public async Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogByCustomerPortfolioId(Guid customerPortfolioId)
        {
            var records = await _repo.GetAllQueryable(c => c.CustomerPortfolioId == customerPortfolioId || c.CustomerPortfolioRequestId == customerPortfolioId, null, null);
            var count = records.Count();

            if (count == 0)
            {
                var portfolio = await _customerPortfolioRepo.GetBy(c => c.Id == customerPortfolioId || c.RequestId == customerPortfolioId);
                if (portfolio != null)
                {
                    records = await _repo.GetAllQueryable(c => c.CustomerPortfolioId == portfolio.Id || c.CustomerPortfolioRequestId == portfolio.RequestId, null, null);
                    count = records.Count();
                }
            }

            var pagedData = records.GetPaginatedReponseAsync(1, count);
            return new PagedResponse<IReadOnlyList<PortfolioActivitylog>>("Success", pagedData, count, 1, count);
        }

        public async Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogBySubPortfolioId(Guid subPortfolioId)
        {
            var records = await _repo.GetAllQueryable(c => c.SubPortfolioId == subPortfolioId || c.SubPortfolioRequestId == subPortfolioId, null, null);
            var count = records.Count();

            if (count == 0)
            {
                // subPortfolioId may be a SubPortfolioRequest.Id — resolve to the linked SubPortfolio.Id
                var request = await _subPortfolioRequestRepo.GetBy(c => c.Id == subPortfolioId);
                if (request?.SubPortfolioId != null)
                {
                    records = await _repo.GetAllQueryable(
                        c => c.SubPortfolioId == request.SubPortfolioId || c.SubPortfolioRequestId == request.Id,
                        null, null);
                    count = records.Count();
                }
            }

            var pagedData = records.GetPaginatedReponseAsync(1, count);
            return new PagedResponse<IReadOnlyList<PortfolioActivitylog>>("Success", pagedData, count, 1, count);
        }
    }
}
