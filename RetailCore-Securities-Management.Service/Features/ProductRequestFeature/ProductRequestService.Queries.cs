using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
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

        public async Task<PagedResponse<IReadOnlyList<ProductRequest>>> GetProductRequests(GetProductRequestFilter filter, AppUser user)
        {
            var records = await _productRequestRepository.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();


            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is null)
                {
                    records = records.Where(
                                c => c.Request.ToLower().Contains(filter.Search.ToLower())
                                ).AsQueryable();
                }
                else
                {
                    switch (filter.FilterParam)
                    {
                        case RequestFilterParam.RequestName:
                            records = records.Where(
                                c => c.Request.ToLower().Contains(filter.Search.ToLower())
                                ).AsQueryable();
                            break;

                        case RequestFilterParam.RequestId:
                            Guid.TryParse(filter.Search, out Guid result);
                            records = records.Where(
                                c => c.Id == result
                                ).AsQueryable();
                            break;

                        case RequestFilterParam.InitiatorName:
                            records = records.Where(
                                c => c.Request.ToLower().Contains(filter.Search.ToLower())
                                ).AsQueryable();
                            break;

                    }

                }
            }
            records = GenericFilters<ProductRequest>
                 .ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));


            if (filter.RequestType_In is not null)
                records = records.Where(c => filter.RequestType_In.Contains(c.RequestType));
            

            if (filter.Initiator_In is not null)
                records = records.Where(c => filter.Initiator_In.Contains(c.InitiatorId));

            //if (filter.Approvers_In is not null)
            //    records = records.Where(c => filter.Approvers_In.Contains(c.Approved_By_Id));

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());


            var count = records.Count();

            var pagedData = records.GetPaginatedReponseAsync(filter.Page, filter.Page_Size);


            return new PagedResponse<IReadOnlyList<ProductRequest>>("Success", pagedData, count, filter.Page, filter.Page_Size);
        }

        public async Task<FileContentResult> DownloadProductRequestsCsv(GetProductRequestFilter filter, AppUser user)
        {
            var records = await _productRequestRepository.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            // Apply filters (same as GetProductRequests)
            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is null)
                {
                    records = records.Where(c => c.Request.ToLower().Contains(filter.Search.ToLower()));
                }
                else
                {
                    switch (filter.FilterParam)
                    {
                        case RequestFilterParam.RequestName:
                            records = records.Where(c => c.Request.ToLower().Contains(filter.Search.ToLower()));
                            break;
                        case RequestFilterParam.RequestId:
                            if (Guid.TryParse(filter.Search, out Guid result))
                            {
                                records = records.Where(c => c.Id == result);
                            }
                            break;
                        case RequestFilterParam.InitiatorName:
                            records = records.Where(c => c.Request.ToLower().Contains(filter.Search.ToLower()));
                            break;
                    }
                }
            }

            records = GenericFilters<ProductRequest>.ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));

            if (filter.RequestType_In is not null)
                records = records.Where(c => filter.RequestType_In.Contains(c.RequestType));

            if (filter.Initiator_In is not null)
                records = records.Where(c => filter.Initiator_In.Contains(c.InitiatorId));

            // Convert data to CSV format
            var csvData = GenerateCsv(records.ToList());

            // Define file name
            var fileName = $"ProductRequests_{DateTime.UtcNow:yyyyMMddHHmmss}.csv";
            var fileBytes = Encoding.UTF8.GetBytes(csvData);

            return new FileContentResult(fileBytes, "text/csv")
            {
                FileDownloadName = fileName,
                
            };
        }

        private string GenerateCsv(List<ProductRequest> records)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Request ID,Request Name,Type,Initiator,Status,Updated At");

            foreach (var record in records)
            {
                sb.AppendLine($"{record.Id},{record.Request},{record.RequestType},{record.InitiatorId},{record.RequestStatus},{record.Updated_At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
            }

            return sb.ToString();
        }

        public async Task<AppResponse<ProductRequest>> GetDetails(Guid id)
        {
            var record = await _productRequestRepository.GetByIdAsync(id);
            if (record is null)
                throw new ValidationException("record not found");

            return new AppResponse<ProductRequest>(record, "Request details");

        }

    }
}
