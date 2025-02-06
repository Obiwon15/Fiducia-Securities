using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public class ProductActivityLogService : IProductActivityLog
    {
        private readonly IGenericRepository<ProductActivityLog> _repo;
        public ProductActivityLogService(IGenericRepository<ProductActivityLog> repo)
        {
            _repo = repo;
        }
        public async Task AddLog(NewProductActivityLogModel model)
        {
            ProductActivityLog log = new ProductActivityLog();
            log.Description = model.Description;
            log.ProductId = model.ProductId;
            log.ProductRequestId = model.ProductRequestId;
            await _repo.AddAsync(log);
        }

        public async Task<PagedResponse<IReadOnlyList<ProductActivityLog>>> GetLogbyProductId(Guid productId)
        {
            var records = await _repo.GetAllQueryable(c => c.ProductId == productId, null, null);

            var count = records.Count();

            var pagedData = records.GetPaginatedReponseAsync(1, count);

            return new PagedResponse<IReadOnlyList<ProductActivityLog>>("Success", pagedData, count, 1, count);
        }

        public async Task<PagedResponse<IReadOnlyList<ProductActivityLog>>> GetLogbyProductRequestId(Guid requestId)
        {
            var records = await _repo.GetAllQueryable(c => c.ProductRequestId == requestId, null, null);

            var count = records.Count();

            var pagedData = records.GetPaginatedReponseAsync(1, count);

            return new PagedResponse<IReadOnlyList<ProductActivityLog>>("Success", pagedData, count, 1, count);
        }
    }
}
