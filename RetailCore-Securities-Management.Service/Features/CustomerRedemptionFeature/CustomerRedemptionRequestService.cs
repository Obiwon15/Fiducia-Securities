using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerRedemptionFeature
{
    public class CustomerRedemptionRequestService
    {
        private readonly IGenericRepository<CustomerMaturityRequest> _repo;

        public CustomerRedemptionRequestService(IGenericRepository<CustomerMaturityRequest> repo)
        {
            _repo = repo;
        }

        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {

            var record = await _repo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request with id not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You cant delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _repo.UpdateAsync(record);

            // Add Audit value for log
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var auditNewValue = JsonSerializer.Serialize<CustomerMaturityRequest>(record, options);

            

            return new AppResponse<bool>(true, "Request has been deleted", null);

        }

        public async Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model)
        {

            var rejectrecord = await _repo.GetByIdAsync(requestId);

            if (rejectrecord is null)
                throw new ValidationException("Request not found");

            if (rejectrecord.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (rejectrecord.RequestStatus == RequestStatus.Approved || rejectrecord.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(rejectrecord.RequestStatus)}");

            var oldRejectRecord = rejectrecord;

            var rejectmsg = "";
            var routemsg = "";

         //   rejectrecord.RecentlyUpdatedMeta = model.RecentlyUpdatedMeta;
         //   rejectrecord.RecentlyUpdated = true;
            rejectrecord.RequestStatus = RequestStatus.InIssue;
            rejectrecord.Approved_By_Id = user.UserId;
            rejectrecord.Approved_By = user.FullName;
            rejectrecord.Approved_By_Branch_Id = user.Branch;
            rejectrecord.LastComment = "";
            rejectrecord.Updated_At = DateTime.UtcNow;
            rejectrecord.Reason = model.Reason;

            if (model?.RouteTo?.UserId != null)
            {
                rejectrecord.InitiatorId = model.RouteTo.UserId.Value;
                rejectrecord.InitiatorName = model.RouteTo.FullName ?? "";
                rejectrecord.Updated_At = DateTime.UtcNow;
                routemsg = $"and routed to {model.RouteTo.FullName}";
            }

            //if (rejectrecord.RequestType == RequestType.Create)
            //    rejectmsg = $"Portolio category creation rejected by {user.FullName} {routemsg}";

            //if (rejectrecord.RequestType == RequestType.Modify)
            //    rejectmsg = $"Portfolio category modification rejected by {user.FullName} {routemsg}";



            rejectrecord.LastComment = rejectmsg;
            await _repo.UpdateAsync(rejectrecord);

         //   await _activitylogService.AddLog(new() { Description = rejectmsg, PortfolioCategoryId = rejectrecord?.PortfolioCategoryId, PortfolioCategoryRequestId = rejectrecord.Id });

            // Add Audit value for log
            // Get product details for logging
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var productName = "";
          

            return new AppResponse<bool>(true, $"Payment  rejected", null);
        }

        private static string Approvemsg(RequestStatus status)
        {
            if (status == RequestStatus.InIssue)
                return "Rejected";
            if (status == RequestStatus.Approved)
                return "Approved";

            return "";
        }


    }
}
