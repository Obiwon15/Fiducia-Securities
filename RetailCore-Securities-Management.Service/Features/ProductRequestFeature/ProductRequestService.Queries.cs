using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature
{
    public partial class ProductRequestService
    {

        public async Task<AppResponse<object>> GetProductRequestStats(string filterBy, AppUser user)
        {
            var records = await _productRequestRepository.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = GenericFilters<ProductRequest>
                 .ApplyOwnerFilter(filterBy, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            anaytics.Add("P", records.Count(c => c.RequestStatus == RequestStatus.InReview));
            anaytics.Add("D", records.Count(c => c.RequestStatus == RequestStatus.Draft));
            anaytics.Add("A", records.Count(c => c.RequestStatus == RequestStatus.Approved));
            anaytics.Add("R", records.Count(c => c.RequestStatus == RequestStatus.InIssue));

            return new AppResponse<object>(anaytics, "Stats");
        }
    }
}
