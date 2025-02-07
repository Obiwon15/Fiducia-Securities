using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature
{
    public partial class ProductRequestService : IProductRequestService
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

        

        public async Task<AppResponse<object>> GetProductRequestStats()
        {
            var records = await _productRequestRepository.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            //records = GenericFilters<ProductRequest>
            //     .ApplyDirectOwnerFilter(filterBy, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            anaytics.Add("P", records.Count(c => c.RequestStatus == RequestStatus.InReview));
            anaytics.Add("D", records.Count(c => c.RequestStatus == RequestStatus.Draft));
            anaytics.Add("A", records.Count(c => c.RequestStatus == RequestStatus.Approved));
            anaytics.Add("R", records.Count(c => c.RequestStatus == RequestStatus.InIssue));

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<PagedResponse<IReadOnlyList<ProductRequest>>> GetProductRequests(GetProductRequestFilter filter)
        {
            var records = await _productRequestRepository.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();


            //if (!string.IsNullOrEmpty(filter.Search))
            //{
            //    if (filter.FilterParam is null)
            //    {
            //        records = records.Where(
            //                    c => c.Request.ToLower().Contains(filter.Search.ToLower())
            //                    ).AsQueryable();
            //    }
            //    else
            //    {
            //        switch (filter.FilterParam)
            //        {
            //            case RequestFilterParam.RequestName:
            //                records = records.Where(
            //                    c => c.Request.ToLower().Contains(filter.Search.ToLower())
            //                    ).AsQueryable();
            //                break;

            //            case RequestFilterParam.RequestId:
            //                Guid.TryParse(filter.Search, out Guid result);
            //                records = records.Where(
            //                    c => c.Id == result
            //                    ).AsQueryable();
            //                break;

            //        }

            //    }
            //}
            //records = GenericFilters<InvestmentProductRequest>
            //     .ApplyDirectOwnerFilter(filter.Filter_by, user, records);

            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));


            //if (filter.RequestType_In is not null)
            //    records = records.Where(c => filter.RequestType_In.Contains(c.RequestType));

            //if (filter.Initiator_In is not null)
            //    records = records.Where(c => filter.Initiator_In.Contains(c.InitiatorId));

            //if (filter.Approvers_In is not null)
            //    records = records.Where(c => filter.Approvers_In.Contains(c.Approved_By_Id));

            //if (filter.Start_Date is not null)
            //    records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            //if (filter.End_Date is not null)
            //    records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());


            var count = records.Count();

            var pagedData = records.GetPaginatedReponseAsync(filter.Page, filter.Page_Size);


            return new PagedResponse<IReadOnlyList<ProductRequest>>("Success", pagedData, count, filter.Page, filter.Page_Size);
        }
    }

}
