using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.ProductFeature
{
    public partial class ProductService
    {

        // Status_In is excluded here — GetProductStats reports an Active/Inactive breakdown, so
        // applying Status_In before computing it would collapse the other bucket's count to zero.
        //
        // Matured is included alongside Active/Inactive: the maturity EOD job now sets a fully
        // matured product's State to Inactive going forward, but historic products that matured
        // before that change still carry the old Matured value — without this they'd stay
        // permanently hidden from the catalog. Folded into the Inactive bucket in GetProductStats
        // below since nothing sets Matured anymore.
        private IQueryable<Product> ApplyNonStatusFilters(GetProductFilters filter, AppUser user, IQueryable<Product> records)
        {
            records = records.Where(c => c.State == ProductState.Active
                                       || c.State == ProductState.Inactive
                                       || c.State == ProductState.Matured);

            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is null)
                {
                    records = records.Where(
                                c => c.ProductName.ToLower().Contains(filter.Search.ToLower())
                                 || c.SecurityCode.ToLower().Contains(filter.Search.ToLower())
                                 || c.SecurityName.ToLower().Contains(filter.Search.ToLower())
                                ).AsQueryable();
                }

                else
                {
                    switch (filter.FilterParam)
                    {
                        case ProductFilterParam.Name:
                            records = records.Where(
                               c => c.ProductName.ToLower().Contains(filter.Search.ToLower())
                               ).AsQueryable();
                            break;

                        case ProductFilterParam.Code:
                            records = records.Where(
                                c => c.SecurityCode.ToLower()==filter.Search.ToLower()
                              ).AsQueryable();
                            break;

                        case ProductFilterParam.SecurityName:
                            records = records.Where(
                               c => c.SecurityName.ToLower().Contains(filter.Search.ToLower())
                               ).AsQueryable();
                            break;

                            //case ProductFilterParam.ProductType:
                            //    var productType = SearchProductTypeEnum(filter.Search.ToLower());

                            //records = records.Where(
                            //  c => c.ProductType == productType
                            //  ).AsQueryable();
                            //  break;

                            //case ProductFilterParam.CustomerCategory:
                            //    var category = SearchCustomerCategoryTypeEnum(filter.Search.ToLower());
                            //    records = records.Where(
                            //          c => c.CustomerCategory == category
                            //          ).AsQueryable();
                            break;
                    }

                }

            }

            records = GenericFilters<Product>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.ProductType_In is not null)
                records = records.Where(c => filter.ProductType_In.Contains(c.ProductType));

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            return records;
        }

        private IQueryable<Product> ApplyListFilters(GetProductFilters filter, AppUser user, IQueryable<Product> records)
        {
            records = ApplyNonStatusFilters(filter, user, records);

            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.State));
            else
                records = records.Where(c => c.State != ProductState.Pending);

            return records;
        }

        public async Task<PagedResponse<IReadOnlyList<Product>>> GetProducts(GetProductFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<Product>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetProductStats(GetProductFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyNonStatusFilters(filter, user, records);

            var active = records.Where(c => c.State == ProductState.Active);
            var inactive = records.Where(c => c.State == ProductState.Inactive || c.State == ProductState.Matured);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", active.Count() + inactive.Count());
            anaytics.Add("A", active.Count());
            anaytics.Add("I", inactive.Count());

            return new AppResponse<object>(anaytics, "Stats");
        }


        public async Task<AppResponse<ProductDetailsModel>> GetProductDetails(Guid id)
        {
            var record = await _repo.GetBy(c => c.Id == id || c.ProductRequestId == id);
            if (record is null)
                throw new ValidationException("Record not found");

            ProductDetailsModel model = new()
            {
                ProductId = record.Id,
                RequestId = record.ProductRequestId,
                Issuer = record.Issuer,
                ProductName = record.ProductName,
                InstrumentName = record.InstrumentName,
                ISIN = record.ISIN,
                BloombergRefNo = record.BloombergRefNo,
                Description = record.Description,
                Currency = record.Currency,
                IssueDate = record.IssueDate,
                MaturityDate = record.MaturityDate,
                FirstSettlementDate = record.FirstSettlementDate,
                CouponRate = record.CouponRate,
                CouponFrequency = record.CouponFrequency,
                LastCouponDate = record.LastCouponDate,
                NextCouponDate = record.NextCouponDate,
                WithouholdingTax = record.WithouholdingTax,
                ProductType = record.ProductType,
                IsDraft = record.State == ProductState.Pending,
                CountBasis = record.CountBasis,

                SecurityCode = record.SecurityCode,
                SecurityName = record.SecurityName,

                InterestBearingInstrumentType = record.InterestBearingInstrumentType,
                SecAndFmdqCharge = record.SecAndFmdqCharge,
                Commsission = record.Commsission,
                Depository = record.Depository
            };

            if (record.ProductType == ProductType.InterestBearing)
            {
                model.CouponRate = record.CouponRate;
                model.CouponFrequency = record.CouponFrequency;
                model.LastCouponDate = record.LastCouponDate;
                model.NextCouponDate = record.NextCouponDate;
                model.WithouholdingTax = record.WithouholdingTax;
            }



            record.RecentlyUpdated = false;
            record.RecentlyUpdatedMeta = null;
            await _repo.UpdateAsync(record);

            // Get product details for logging
            //var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = model.Id == null ? "" : model.Id.ToString(),
            //    productName = model.ProductInfo.ProductName == null ? "" : model.ProductInfo.ProductName.ToString(),
            //    productType = model.ProductType == null ? "" : model.ProductType.ToString(),
            //}, options);

            return new AppResponse<ProductDetailsModel>(model, "product details", null);

        }

    }
}
