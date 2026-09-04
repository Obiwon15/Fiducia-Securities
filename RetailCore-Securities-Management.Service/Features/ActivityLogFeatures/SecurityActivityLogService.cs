using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public class SecurityActivityLogService : ISecurityActivityLogService
    {
        private readonly IGenericRepository<SecurityActivityLog> _logRepo;

        public SecurityActivityLogService(IGenericRepository<SecurityActivityLog> logRepo)
        {
            _logRepo = logRepo;
        }

        public async Task AddLog(NewSecurityBookingLogModel model)
        {
            var log = new SecurityActivityLog
            {               
                SecurityBookingId = model.SecurityBookingId,
                SecurityBookingRequestId = model.SecurityBookingRequestId,
                Description = model.Description, 
                Created_By_Id = model.MakerId,
                Created_By = model.MakerName
            };

            await _logRepo.AddAsync(log);
        }

        public async Task<PagedResponse<IReadOnlyList<SecurityActivityLog>>> GetLogBySecurityBookingId(Guid securityBookingId)
        {
            var records = await _logRepo.GetAllQueryable(l => l.SecurityBookingRequestId == securityBookingId || l.SecurityBookingId == securityBookingId);
            var count = records.Count();
            var pagedData = records.GetPaginatedReponseAsync(1, count);
            return new PagedResponse<IReadOnlyList<SecurityActivityLog>>("Success", pagedData, count);
        }

        public async Task<PagedResponse<IReadOnlyList<SecurityActivityLog>>> GetLogByRequestId(Guid requestId)
        {
            var records = await _logRepo.GetAllQueryable(l => l.SecurityBookingRequestId == requestId);
            var pagedData = records.GetPaginatedReponseAsync(1, records.Count());

            return new PagedResponse<IReadOnlyList<SecurityActivityLog>>("Success", pagedData, records.Count());
        }
    }
}
