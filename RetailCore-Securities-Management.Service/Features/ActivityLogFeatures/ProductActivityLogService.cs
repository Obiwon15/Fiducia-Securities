using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public class ProductActivityLogService : IProductActivityLog
    {
        private readonly IGenericRepository<ProductActivityLog> _repo;
        private readonly IGenericRepository<Product> _productRepo;

        public ProductActivityLogService(IGenericRepository<ProductActivityLog> repo, IGenericRepository<Product> productRepo)
        {
            _repo = repo;
            _productRepo = productRepo;
        }

        public async Task AddLog(NewProductActivityLogModel model)
        {
            ProductActivityLog log = new ProductActivityLog();
            log.Description = model.Description;
            log.ProductId = model.ProductId;
            log.ProductRequestId = model.ProductRequestId;
            log.Created_By = model.InitiatorName;
            log.Created_By_Id = model.InitiatorId;
            await _repo.AddAsync(log);
        }

        public async Task<PagedResponse<IReadOnlyList<ProductActivityLog>>> GetLogs(Guid id)
        {
            var records = await _repo.GetAllQueryable(c => c.ProductRequestId == id || c.ProductId == id, null, null);
            var count = records.Count();

            if (count == 0)
            {
                var product = await _productRepo.GetBy(c => c.Id == id || c.ProductRequestId == id);
                if (product != null)
                {
                    records = await _repo.GetAllQueryable(c => c.ProductRequestId == product.ProductRequestId || c.ProductId == product.Id, null, null);
                    count = records.Count();
                }
            }

            var pagedData = records.GetPaginatedReponseAsync(1, count);
            return new PagedResponse<IReadOnlyList<ProductActivityLog>>("Success", pagedData, count, 1, count);
        }
    }
}
