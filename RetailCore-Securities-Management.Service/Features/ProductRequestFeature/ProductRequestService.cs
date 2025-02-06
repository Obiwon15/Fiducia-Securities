using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature
{
    public partial class ProductRequestService
    {
        private IGenericRepository<ProductRequest> _productRequestRepository;
        private IGenericRepository<Product> _productRepository;
        private IProductActivityLog _activitylogService;
        public ProductRequestService(IGenericRepository<ProductRequest> productRequestRepository, IGenericRepository<Product> productRepository, IProductActivityLog activitylogService)
        {
            _productRequestRepository = productRequestRepository;
            _productRepository = productRepository;
            _activitylogService = activitylogService;
        }
    }
}
