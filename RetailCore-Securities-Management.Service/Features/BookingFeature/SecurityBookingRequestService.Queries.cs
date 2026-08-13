using NPOI.HSSF.Record;
using NPOI.HSSF.Util;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingRequestService
    {

        // Filters shared by the list and the stats breakdown. Status_In is deliberately excluded here —
        // the stats breakdown counts per status, so applying Status_In before computing it would
        // collapse every other status's count to zero whenever the list is scoped to one status.
        private IQueryable<SecurityBookingRequest> ApplyNonStatusFilters(GetSecurityBookingRequestFilters filter, AppUser user, IQueryable<SecurityBookingRequest> records)
        {
            records = GenericFilters<SecurityBookingRequest>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);

            // Preserves the old GetStats(category) cast-based filter for backward compatibility.
            if (filter.Category is not null)
                records = records.Where(c => c.BookingTransactionType == (BookingTransactionType)filter.Category.Value);

            return records;
        }

        private IQueryable<SecurityBookingRequest> ApplyListFilters(GetSecurityBookingRequestFilters filter, AppUser user, IQueryable<SecurityBookingRequest> records)
        {
            records = ApplyNonStatusFilters(filter, user, records);

            if (filter.Status_In != null && filter.Status_In.Any())
            {
                records = records.Where(r => filter.Status_In.Contains(r.RequestStatus));
            }

            return records;
        }

        public async Task<PagedResponse<IReadOnlyList<SecurityBookingRequest>>> GetAll(GetSecurityBookingRequestFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);

            records = ApplyListFilters(filter, user, records);

            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            SecurityBookingRequest targetRecord = null;

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                
                if (filter.FilterParam is not null)
                {
                    switch (filter.FilterParam)
                    {
                        case SecurityBookingFilterParam.SecurityCode:
                            // Step 1: Find the record matching the search ID
                            if (Guid.TryParse(filter.Search, out var searchGuid))
                            {
                                records = records.Where(c => c.SecurityBookingId.HasValue && c.SecurityBookingId.Value == searchGuid);
                                targetRecord = records.FirstOrDefault();
                            }
                            if (targetRecord != null && targetRecord.BulkUploadId.HasValue)
                            {
                                // Step 2: Find all records with the same BulkUploadId
                                var bulkGroup = records
                                    .Where(r => r.BulkUploadId == targetRecord.BulkUploadId)
                                    .ToList();

                                // Step 3: Merge MetaInfo from all records in the group
                                var metaObjects = bulkGroup
                                    .Where(x => !string.IsNullOrWhiteSpace(x.MetaInfo))
                                    .Select(x => JsonDocument.Parse(x.MetaInfo).RootElement)
                                    .ToList();

                                var mergedMetaArray = JsonSerializer.Serialize(metaObjects);

                                // Step 4: Assign merged MetaInfo to the target record
                                targetRecord.MetaInfo = mergedMetaArray;
                            }
                            break;

                        case SecurityBookingFilterParam.SecurityName:
                            records = records.Where(x => (x.Request != null && x.Request.ToLower().Contains(filter.Search.ToLower())) || x.Id.ToString().ToLower() == filter.Search).AsQueryable();

                            break;
                    }
                }
                else
                {
                    records = records.Where(x => (x.Request != null && x.Request.ToLower().Contains(filter.Search.ToLower())) || x.Id.ToString().ToLower() == filter.Search || (x.SecurityBookingId.HasValue && x.SecurityBookingId.Value.ToString() == filter.Search)).AsQueryable();
                } 

                var counts = records.Count();
                var pagedResults = records.Paginate(filter.Page, filter.Page_Size);

                return new PagedResponse<IReadOnlyList<SecurityBookingRequest>>("Success", pagedResults.ToList(), counts, filter.Page, filter.Page_Size);
            }
          
            var withBulkId = records.Where(r => r.BulkUploadId.HasValue).ToList();
            var withoutBulkId = records.Where(r => !r.BulkUploadId.HasValue).ToList();

            var grouped = withBulkId
                .GroupBy(r => r.BulkUploadId.Value)
                .Select(g =>
                {
                    var first = g.First();

                    var metaObjects = g
                        .Where(x => !string.IsNullOrWhiteSpace(x.MetaInfo))
                        .Select(x => JsonDocument.Parse(x.MetaInfo).RootElement)
                        .ToList();

                    var mergedMetaArray = JsonSerializer.Serialize(metaObjects);

                    first.MetaInfo = mergedMetaArray;

                    return first;
                })
                .ToList();

            var finalRecords = grouped.Concat(withoutBulkId).AsQueryable();

            finalRecords = finalRecords.OrderByDescending(x => x.Updated_At);

            var count = finalRecords.Count();
            var pagedResult = finalRecords.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<SecurityBookingRequest>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);

            //var records = await _repo.GetAllQueryable(null, null, null);
            //records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            //records = records.Where(c => c.RequestStatus == RequestStatus.InReview || c.RequestStatus == RequestStatus.Approved || c.RequestStatus == RequestStatus.Draft);

            ////if (!string.IsNullOrEmpty(filter.Search))
            ////{
            ////    if (filter.FilterParam is not null)
            ////    {
            ////        // Add filter logic here if needed
            ////    }
            ////}

            //records = GenericFilters<SecurityBookingRequest>
            //         .ApplyOwnerFilter(filter.Filter_by, user, records);

            //if (filter.Status_In is not null)
            //    records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));
            //else
            //    records = records.Where(c => c.RequestStatus != RequestStatus.Draft);

            ////if (filter.Category is not null)
            ////    records = records.Where(c => filter.Category == filter.Category.Value);

            //if (filter.Start_Date is not null)
            //    records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            //if (filter.End_Date is not null)
            //    records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            //var count = records.Count();

            //var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            //return new PagedResponse<IReadOnlyList<SecurityBookingRequest>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<object>> GetStats(GetSecurityBookingRequestFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyNonStatusFilters(filter, user, records);
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                if (filter.FilterParam is not null)
                {
                    switch (filter.FilterParam)
                    {
                        case SecurityBookingFilterParam.SecurityCode:
                            // Step 1: Find the record matching the search ID
                            if (Guid.TryParse(filter.Search, out var searchGuid))
                            {
                                records = records.Where(c => c.SecurityBookingId.HasValue && c.SecurityBookingId.Value == searchGuid);
                            }
                            break;

                        case SecurityBookingFilterParam.SecurityName:
                            records = records.Where(x => (x.Request != null && x.Request.ToLower().Contains(filter.Search.ToLower())) || x.Id.ToString().ToLower() == filter.Search).AsQueryable();

                            break;
                    }
                }
                else
                {
                    records = records.Where(x => (x.Request != null && x.Request.ToLower().Contains(filter.Search.ToLower())) || x.Id.ToString().ToLower() == filter.Search || (x.SecurityBookingId.HasValue && x.SecurityBookingId.Value.ToString() == filter.Search)).AsQueryable();
                }
            }

            var analytics = new Dictionary<string, int>
            {
                {
                    "All", records.Count()
                },
                {
                    "P", records.Count(c => c.RequestStatus == RequestStatus.InReview)
                },
                { "D", records.Count(c => c.RequestStatus == RequestStatus.Draft) },
                { "A", records.Count(c => c.RequestStatus == RequestStatus.Approved) },
                {  "R", records.Count(c => c.RequestStatus == RequestStatus.InIssue) }



            };

            return new AppResponse<object>(analytics, "Stats");
        }


        public async Task<AppResponse<SecurityBookingRequestDetailsModel>> GetDetails(Guid id)
        {
            var record = await _repo.GetBy(c => c.Id == id || c.SecurityBookingId == id);
            if (record is null)
                throw new ValidationException("Record not found");

            SecurityBookingRequestDetailsModel model = new()
            {
                Id = record.Id,
                SecurityBookingId = record.SecurityBookingId,
                Request = record.Request,
                RequestType = record.RequestType,
                InitiatorId = record.InitiatorId,
                InitiatorName = record.InitiatorName,
                RequestStatus = record.RequestStatus,
                MetaInfo = record.MetaInfo,
                LastComment = record.LastComment,
                RecentlyUpdated = record.RecentlyUpdated,
                RecentlyUpdatedMeta = record.RecentlyUpdatedMeta,
                Reason = record.Reason,
                BookingTransactionType = record.BookingTransactionType,
                CustodyCharges = !string.IsNullOrEmpty(record.CustodyChargeMetaInfo) ? JsonSerializer.Deserialize<List<CustodyChargeObject>>(record.CustodyChargeMetaInfo) : new List<CustodyChargeObject>()
            };

            record.RecentlyUpdated = false;
            record.RecentlyUpdatedMeta = null;
            await _repo.UpdateAsync(record);

            return new AppResponse<SecurityBookingRequestDetailsModel>(model, "Security booking request details", null);
        }


        public async Task<AppResponse<BulkUploadSummaryModel>> GetBulkUploadSummary(Guid bulkUploadId, AppUser user)
        {
            var records = await _repo.GetAllQueryable(x => x.BulkUploadId == bulkUploadId);

            if (!records.Any())
            {
                return new AppResponse<BulkUploadSummaryModel>(null, "Bulk upload not found", "No records found for the specified bulk upload ID");
            }

            var firstRecord = records.First();
            var summary = new BulkUploadSummaryModel
            {
                BulkUploadId = bulkUploadId,
                UploadDate = firstRecord.Created_At,
                UploadedBy = firstRecord.InitiatorName,
                TransactionType = firstRecord.BookingTransactionType,
                TotalRecords = records.Count(),
                SuccessfulRecords = records.Count(x => x.RequestStatus == RequestStatus.Approved),
                FailedRecords = records.Count(x => x.RequestStatus == RequestStatus.InIssue),
                Records = records.Select(r => new SecurityBookingRequestDetailsModel
                {
                    Id = r.Id,
                    SecurityBookingId = r.SecurityBookingId,
                    Request = r.Request,
                    RequestType = r.RequestType,
                    InitiatorId = r.InitiatorId,
                    InitiatorName = r.InitiatorName,
                    RequestStatus = r.RequestStatus,
                    MetaInfo = r.MetaInfo,
                    LastComment = r.LastComment,
                    RecentlyUpdated = r.RecentlyUpdated,
                    RecentlyUpdatedMeta = r.RecentlyUpdatedMeta,
                    Reason = r.Reason,
                    BookingTransactionType = r.BookingTransactionType,
                    BulkUploadId = r.BulkUploadId,
                    BulkUploadSequence = r.BulkUploadSequence,
                    BulkUploadTotalCount = r.BulkUploadTotalCount
                }).ToList()
            };

            return new AppResponse<BulkUploadSummaryModel>(summary, "Bulk upload summary retrieved successfully");
        }

    }
}
