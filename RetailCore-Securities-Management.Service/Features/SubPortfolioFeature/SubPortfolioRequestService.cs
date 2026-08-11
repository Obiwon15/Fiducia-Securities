using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Exceptions;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature
{
    public class SubPortfolioRequestService : ISubPortfolioRequestService
    {
        private readonly IGenericRepository<SubPortfolioRequest> _requestRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly IGenericRepository<SecurityBooking> _repoBooking;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly IPortfolioActivityLogService _activityplogService;

        public SubPortfolioRequestService(
            IGenericRepository<SubPortfolioRequest> requestRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            IGenericRepository<SecurityBooking> repoBooking,
            ISecurityActivityLogService activitylogService,
            IPortfolioActivityLogService activityplogService)
        {
            _requestRepo = requestRepo;
            _subPortfolioRepo = subPortfolioRepo;
            _repoBooking = repoBooking;
            _activitylogService = activitylogService;
            _activityplogService = activityplogService;
        }

        private async Task<SubPortfolioRequest> GetOrCreateSubPortfolioRequest(CreateSubPortfolioModel model)
        {
            SubPortfolioRequest request = null;
            if (string.IsNullOrWhiteSpace(model.RequestId))
            {
                request = new SubPortfolioRequest();
                request.RequestId = $"SPF{UniqueIdGenerator.GetUniqueIdentifier(3)}".ToUpper();
            }
            else
            {
                request = await _requestRepo.GetBy(x => x.RequestId == model.RequestId && !x.Deleted);
                if (request == null)
                    throw new ValidationException("Request not found");
            }

            return request;
        }

        public async Task<AppResponse<Guid>> CreateRequest(CreateSubPortfolioModel model, AppUser user, string token)
        {
            var validationContext = new ValidationContext(model);
            var validationResults = new List<ValidationResult>();
            Validator.TryValidateObject(model, validationContext, validationResults, true);

            if (validationResults.Any())
            {
                var errors = string.Join("; ", validationResults.Select(r => r.ErrorMessage));
                throw new ValidationException(errors);
            }

            // Check for duplicate code only if not saving as draft
            if (!model.SaveAsDraft)
            {
                var existingCode = await _subPortfolioRepo.GetBy(x => 
                    x.SubPortfolioCode.Trim().ToLower() == model.SubPortfolioCode.Trim().ToLower() && !x.Deleted);
                if (existingCode != null)
                {
                    throw new ValidationException($"Sub-portfolio code '{model.SubPortfolioCode}' already exists. Code must be globally unique.");
                }
            }

            if (model.PortfolioCategory != Portfolio_Type_Category.FVPL &&
                model.PortfolioCategory != Portfolio_Type_Category.FVOCI &&
                model.PortfolioCategory != Portfolio_Type_Category.Amortized_Cost)
            {
                throw new ValidationException("Classification must be FVPL, FVOCI, or HTM (Amortized_Cost)");
            }

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var request = await GetOrCreateSubPortfolioRequest(model);
            SubPortfolioMapper.RequestMapping(model, RequestType.Create, "creation", user, options, request);
            request.RequestStatus = model.SaveAsDraft ? RequestStatus.Draft : RequestStatus.InReview;

            if (request.Id == Guid.Empty)
                await _requestRepo.AddAsync(request);
            else
                await _requestRepo.UpdateAsync(request);

            string description = model.SaveAsDraft 
                ? $"Sub-portfolio creation request saved as draft for {model.SubPortfolioName} by {user.FullName}"
                : $"Sub-portfolio creation request submitted for {model.SubPortfolioName} by {user.FullName}";

            // If super user and not draft, auto-approve
            if (!model.SaveAsDraft && user.Is_Super.ToLower() == "true")
            {
                await ApproveRequest(request.Id, user, token);
                description = $"Sub-portfolio created and approved for {model.SubPortfolioName} by {user.FullName}";
                var approvedRequest = await _requestRepo.GetByIdAsync(request.Id);
                if (approvedRequest?.SubPortfolioId != null)
                {
                    await _activitylogService.AddLog(new() 
                    { 
                        Description = description,
                        SecurityBookingId = null,
                        SecurityBookingRequestId = null
                    });

                    return new AppResponse<Guid>(approvedRequest.SubPortfolioId.Value, "Sub-portfolio created and approved successfully", null);
            }
            }
            else
            {
                await _activityplogService.AddLog(new() 
                { 
                    Description = description,
                    SecurityBookingId = null,
                    SecurityBookingRequestId = null,
                    SubPortfolioId = null,
                    SubPortfolioRequestId = request.Id
                });
            }

            var message = model.SaveAsDraft 
                ? "Sub-portfolio request saved as draft" 
                : "Sub-portfolio creation request submitted successfully";
            return new AppResponse<Guid>(request.Id, message, null);
        }

        public async Task<AppResponse<Guid>> CreateUpdateRequest(Guid subPortfolioId, UpdateSubPortfolioModel model, AppUser user, string token)
        {
            var validationContext = new ValidationContext(model);
            var validationResults = new List<ValidationResult>();
            Validator.TryValidateObject(model, validationContext, validationResults, true);

            if (validationResults.Any())
            {
                var errors = string.Join("; ", validationResults.Select(r => r.ErrorMessage));
                throw new ValidationException(errors);
            }

            // Verify sub-portfolio exists
            var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
            if (subPortfolio == null || subPortfolio.Deleted)
            {
                throw new ValidationException("Sub-portfolio not found");
            }

            // Check for duplicate code only if not saving as draft
            if (!model.SaveAsDraft)
            {
                var existingCode = await _subPortfolioRepo.GetBy(x => 
                    x.SubPortfolioCode.Trim().ToLower() == model.SubPortfolioCode.Trim().ToLower() && 
                    x.Id != subPortfolioId && 
                    !x.Deleted);
                if (existingCode != null)
                {
                    throw new ValidationException($"Sub-portfolio code '{model.SubPortfolioCode}' already exists. Code must be globally unique.");
                }
            }

            if (model.PortfolioCategory != Portfolio_Type_Category.FVPL &&
                model.PortfolioCategory != Portfolio_Type_Category.FVOCI &&
                model.PortfolioCategory != Portfolio_Type_Category.Amortized_Cost)
            {
                throw new ValidationException("Classification must be FVPL, FVOCI, or HTM (Amortized_Cost)");
            }

            // Check if deactivating and has active positions 
            if (subPortfolio.Status == SubPortfolioStatus.Active && 
                model.Status == SubPortfolioStatus.Inactive)
            {
                var hasActivePositions = await HasActivePositions(subPortfolioId);
                if (hasActivePositions)
                {
                    throw new ValidationException("Cannot deactivate sub-portfolio with active positions. Please close all positions first.");
                }
            }

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var request = new SubPortfolioRequest();
            request.RequestId = $"SPF{UniqueIdGenerator.GetUniqueIdentifier(3)}".ToUpper();
            SubPortfolioMapper.RequestMapping(model, subPortfolioId, RequestType.Modify, "modification", user, options, request);
            request.RequestStatus = model.SaveAsDraft ? RequestStatus.Draft : RequestStatus.InReview;

            await _requestRepo.AddAsync(request);

            string description = model.SaveAsDraft 
                ? $"Sub-portfolio modification request saved as draft for {model.SubPortfolioName} by {user.FullName}"
                : $"Sub-portfolio modification request submitted for {model.SubPortfolioName} by {user.FullName}";

            // If super user and not draft, auto-approve
            if (!model.SaveAsDraft && user.Is_Super.ToLower() == "true")
            {
                await ApproveRequest(request.Id, user, token);
                description = $"Sub-portfolio modified and approved for {model.SubPortfolioName} by {user.FullName}";
                await _activitylogService.AddLog(new() 
                { 
                    Description = description,
                    SecurityBookingId = null,
                    SecurityBookingRequestId = null
                });

                return new AppResponse<Guid>(request.Id, "Sub-portfolio modification approved successfully", null);
            }
            else
            {
                await _activityplogService.AddLog(new() 
                { 
                    Description = description,
                    SecurityBookingId = null,
                    SecurityBookingRequestId = null,
                    SubPortfolioId = subPortfolioId,
                    SubPortfolioRequestId = request.Id
                });
            }

            var message = model.SaveAsDraft 
                ? "Sub-portfolio modification request saved as draft" 
                : "Sub-portfolio modification request submitted successfully";
            return new AppResponse<Guid>(request.Id, message, null);
        }

        public async Task<AppResponse<Guid>> CreateDeactivationRequest(Guid subPortfolioId, DeactivateSubPortfolioModel model, AppUser user, string token)
        {
            var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
            if (subPortfolio == null || subPortfolio.Deleted)
            {
                throw new ValidationException("Sub-portfolio not found");
            }

            if (subPortfolio.Status == SubPortfolioStatus.Inactive)
            {
                throw new ValidationException("Sub-portfolio is already inactive");
            }

            // Check if sub-portfolio has active positions (only if not saving as draft)
            if (!model.SaveAsDraft)
            {
                var hasActivePositions = await HasActivePositions(subPortfolioId);
                if (hasActivePositions)
                {
                    throw new ValidationException("Cannot deactivate sub-portfolio with active positions. Please close all positions first.");
                }
            }

            model.SubPortfolioId = subPortfolioId;
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var request = new SubPortfolioRequest();
            request.RequestId = $"SPF{UniqueIdGenerator.GetUniqueIdentifier(3)}".ToUpper();
            SubPortfolioMapper.RequestMapping(model, subPortfolioId, RequestType.Deactivation, "deactivation", user, options, request);
            request.RequestStatus = model.SaveAsDraft ? RequestStatus.Draft : RequestStatus.InReview;

            await _requestRepo.AddAsync(request);

            string description = model.SaveAsDraft 
                ? $"Sub-portfolio deactivation request saved as draft for {subPortfolio.SubPortfolioName} by {user.FullName}"
                : $"Sub-portfolio deactivation request submitted for {subPortfolio.SubPortfolioName} by {user.FullName}";

            // If super user and not draft, auto-approve
            if (!model.SaveAsDraft && user.Is_Super.ToLower() == "true")
            {
                await ApproveRequest(request.Id, user, token);
                description = $"Sub-portfolio deactivated and approved for {subPortfolio.SubPortfolioName} by {user.FullName}";
                await _activitylogService.AddLog(new() 
                { 
                    Description = description,
                    SecurityBookingId = null,
                    SecurityBookingRequestId = null
                });

                return new AppResponse<Guid>(request.Id, "Sub-portfolio deactivation approved successfully", null);
            }
            else
            {
                await _activityplogService.AddLog(new() 
                { 
                    Description = description,
                    SecurityBookingId = null,
                    SecurityBookingRequestId = null,
                    SubPortfolioId = subPortfolioId,
                    SubPortfolioRequestId = request.Id
                });
            }

            var message = model.SaveAsDraft 
                ? "Sub-portfolio deactivation request saved as draft" 
                : "Sub-portfolio deactivation request submitted successfully";
            return new AppResponse<Guid>(request.Id, message, null);
        }

        public async Task<AppResponse<bool>> ApproveOrRejectRequest(Guid requestId, AppUser user, string token, ApproveRejectRequestModel model)
        {
            if (string.IsNullOrWhiteSpace(model?.Action))
                throw new ValidationException("Action is required. Must be 'approve' or 'reject'");

            var action = model.Action.ToLower().Trim();
            if (action != "approve" && action != "reject")
                throw new ValidationException("Action must be 'approve' or 'reject'");

            if (action == "approve")
            {
                return await ApproveRequest(requestId, user, token);
            }
            else
            {
                return await RejectRequest(requestId, user, model);
            }
        }

        private async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user, string token)
        {
            var record = await _requestRepo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(record.RequestStatus)}");

            var oldRecordValue = record;

            SubPortfolioMapper.RequestApprovalMapping(user, record);
            record.Updated_At = DateTime.UtcNow;

            switch (record.RequestType)
            {
                case RequestType.Create:
                    await ApproveSubPortfolioCreation(record, user, token);
                    break;
                case RequestType.Modify:
                    await ApproveSubPortfolioModification(record, user, token);
                    break;
                case RequestType.Deactivation:
                    await ApproveSubPortfolioDeactivation(record, user, token);
                    break;
            }

            var description = $"Sub-portfolio {record.RequestType.ToString().ToLower()} request approved for {record.Request} by {user.FullName}";
            await _activitylogService.AddLog(new() 
            { 
                Description = description,
                SecurityBookingId = null,
                SecurityBookingRequestId = null
            });

            return new AppResponse<bool>(true, $"Sub-Portfolio {record.RequestType.ToString()} approved", null);
        }

        private async Task ApproveSubPortfolioCreation(SubPortfolioRequest request, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<CreateSubPortfolioModel>(request.MetaInfo, options);

            if (model == null)
                throw new ValidationException("Invalid request data");

            // Validate the model
            var validationContext = new ValidationContext(model);
            var validationResults = new List<ValidationResult>();
            Validator.TryValidateObject(model, validationContext, validationResults, true);

            if (validationResults.Any())
            {
                var errors = string.Join("; ", validationResults.Select(r => r.ErrorMessage));
                throw new ValidationException(errors);
            }

            // Check for duplicate code
            var existingCode = await _subPortfolioRepo.GetBy(x => 
                x.SubPortfolioCode.Trim().ToLower() == model.SubPortfolioCode.Trim().ToLower() && !x.Deleted);
            if (existingCode != null)
            {
                throw new ValidationException($"Sub-portfolio code '{model.SubPortfolioCode}' already exists. Code must be globally unique.");
            }

            var subPortfolio = SubPortfolioMapper.MapToSubPortfolio(model, user);
            subPortfolio.ApprovedOn = DateTime.UtcNow;
            subPortfolio.Approved_By = user.FullName;
            subPortfolio.Approved_By_Id = user.UserId;
            subPortfolio.Approved_By_Branch_Id = user.BranchCode;

            await _subPortfolioRepo.AddAsync(subPortfolio);

            request.SubPortfolioId = subPortfolio.Id;
            request.RequestStatus = RequestStatus.Approved;

            await _requestRepo.UpdateAsync(request);

            var description = $"Sub-portfolio created and approved for {subPortfolio.SubPortfolioName} by {user.FullName}";
            await _activityplogService.AddLog(new() 
            { 
                Description = description,
                SecurityBookingId = null,
                SecurityBookingRequestId = null,
                SubPortfolioId = subPortfolio.Id,
                SubPortfolioRequestId = request.Id
            });
        }

        private async Task ApproveSubPortfolioModification(SubPortfolioRequest request, AppUser user, string token)
        {
            if (request.SubPortfolioId == null)
                throw new ValidationException("No sub-portfolio attached to this request");

            var subPortfolio = await _subPortfolioRepo.GetByIdAsync(request.SubPortfolioId.Value);
            if (subPortfolio == null || subPortfolio.Deleted)
                throw new ValidationException("Sub-portfolio not found");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<UpdateSubPortfolioModel>(request.MetaInfo, options);

            if (model == null)
                throw new ValidationException("Invalid request data");

            // Validate the model
            var validationContext = new ValidationContext(model);
            var validationResults = new List<ValidationResult>();
            Validator.TryValidateObject(model, validationContext, validationResults, true);

            if (validationResults.Any())
            {
                var errors = string.Join("; ", validationResults.Select(r => r.ErrorMessage));
                throw new ValidationException(errors);
            }

            // Check for duplicate code
            var existingCode = await _subPortfolioRepo.GetBy(x => 
                x.SubPortfolioCode.Trim().ToLower() == model.SubPortfolioCode.Trim().ToLower() && 
                x.Id != subPortfolio.Id && 
                !x.Deleted);
            if (existingCode != null)
            {
                throw new ValidationException($"Sub-portfolio code '{model.SubPortfolioCode}' already exists. Code must be globally unique.");
            }

            var oldSubPortfolio = new SubPortfolio
            {
                SubPortfolioName = subPortfolio.SubPortfolioName,
                SubPortfolioCode = subPortfolio.SubPortfolioCode,
                PortfolioCategory = subPortfolio.PortfolioCategory,
                Status = subPortfolio.Status,
                Description = subPortfolio.Description
            };

            SubPortfolioMapper.MapToSubPortfolio(model, subPortfolio, user);

            await _subPortfolioRepo.UpdateAsync(subPortfolio);

            request.RequestStatus = RequestStatus.Approved;

            await _requestRepo.UpdateAsync(request);

            var description = $"Sub-portfolio modified and approved for {subPortfolio.SubPortfolioName} by {user.FullName}";
            await _activityplogService.AddLog(new() 
            { 
                Description = description,
                SecurityBookingId = null,
                SecurityBookingRequestId = null,
                SubPortfolioId = subPortfolio.Id,
                SubPortfolioRequestId = request.Id
            });
        }

        private async Task ApproveSubPortfolioDeactivation(SubPortfolioRequest request, AppUser user, string token)
        {
            if (request.SubPortfolioId == null)
                throw new ValidationException("No sub-portfolio attached to this request");

            var subPortfolio = await _subPortfolioRepo.GetByIdAsync(request.SubPortfolioId.Value);
            if (subPortfolio == null || subPortfolio.Deleted)
                throw new ValidationException("Sub-portfolio not found");

            if (subPortfolio.Status == SubPortfolioStatus.Inactive)
                throw new ValidationException("Sub-portfolio is already inactive");

            // Check if sub-portfolio has active positions
            var hasActivePositions = await HasActivePositions(subPortfolio.Id);
            if (hasActivePositions)
            {
                throw new ValidationException("Cannot deactivate sub-portfolio with active positions. Please close all positions first.");
            }

            subPortfolio.Status = SubPortfolioStatus.Inactive;
            subPortfolio.Updated_At = DateTime.UtcNow;

            await _subPortfolioRepo.UpdateAsync(subPortfolio);

            request.RequestStatus = RequestStatus.Approved;

            await _requestRepo.UpdateAsync(request);

            var description = $"Sub-portfolio deactivated and approved for {subPortfolio.SubPortfolioName} by {user.FullName}";
            await _activityplogService.AddLog(new() 
            { 
                Description = description,
                SecurityBookingId = null,
                SecurityBookingRequestId = null,
                SubPortfolioId = subPortfolio.Id,
                SubPortfolioRequestId = request.Id
            });
        }

        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {
            var record = await _requestRepo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request with id not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You can't delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _requestRepo.UpdateAsync(record);

            var description = $"Sub-portfolio {record.RequestType.ToString().ToLower()} request deleted for {record.Request} by {user.FullName}";
            await _activityplogService.AddLog(new() 
            { 
                Description = description,
                SecurityBookingId = null,
                SecurityBookingRequestId = null,
                SubPortfolioId = record.SubPortfolioId,
                SubPortfolioRequestId = record.Id
            });

            return new AppResponse<bool>(true, "Request has been deleted", null);
        }

        public async Task<AppResponse<Guid>> WithdrawRequest(Guid requestId, AppUser user)
        {
            var record = await _requestRepo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus != RequestStatus.InReview)
            {
                throw new ValidationException("Request must be in InReview status to withdraw");
            }

            record.Updated_At = DateTime.UtcNow;
            record.RequestStatus = RequestStatus.Draft;

            await _requestRepo.UpdateAsync(record);

            var description = $"Sub-portfolio {record.RequestType.ToString().ToLower()} request withdrawn (moved to draft) for {record.Request} by {user.FullName}";
            await _activityplogService.AddLog(new() 
            { 
                Description = description,
                SecurityBookingId = null,
                SecurityBookingRequestId = null,
                SubPortfolioId = record.SubPortfolioId,
                SubPortfolioRequestId = record.Id
            });

            return new AppResponse<Guid>(record.Id, "Request withdrawn and saved as draft", null);
        }

        private async Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, ApproveRejectRequestModel model)
        {
            var rejectrecord = await _requestRepo.GetByIdAsync(requestId);

            if (rejectrecord is null)
                throw new ValidationException("Request not found");

            if (rejectrecord.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot reject a request in draft");

            if (rejectrecord.RequestStatus == RequestStatus.Approved || rejectrecord.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(rejectrecord.RequestStatus)}");

            var rejectmsg = "";
            var routemsg = "";

            rejectrecord.RecentlyUpdated = true;
            rejectrecord.RequestStatus = RequestStatus.InIssue;
            rejectrecord.Approved_By_Id = user.UserId;
            rejectrecord.Approved_By = user.FullName;
            rejectrecord.Approved_By_Branch_Id = user.BranchCode;
            rejectrecord.LastComment = "";
            rejectrecord.Updated_At = DateTime.UtcNow;
            rejectrecord.Reason = model.Reason;

            if (rejectrecord.RequestType == RequestType.Create)
                rejectmsg = $"Sub-portfolio creation rejected by {user.FullName} {routemsg}";
            else if (rejectrecord.RequestType == RequestType.Modify)
                rejectmsg = $"Sub-portfolio modification rejected by {user.FullName} {routemsg}";
            else if (rejectrecord.RequestType == RequestType.Deactivation)
                rejectmsg = $"Sub-portfolio deactivation rejected by {user.FullName} {routemsg}";

            rejectrecord.LastComment = rejectmsg;
            await _requestRepo.UpdateAsync(rejectrecord);

            await _activityplogService.AddLog(new() 
            { 
                Description = rejectmsg,
                SecurityBookingId = null,
                SecurityBookingRequestId = null,
                SubPortfolioId = rejectrecord.SubPortfolioId,
                SubPortfolioRequestId = rejectrecord.Id
            });

            return new AppResponse<bool>(true, $"Sub-portfolio {rejectrecord.RequestType.ToString()} rejected", null);
        }

        private string Approvemsg(RequestStatus status)
        {
            return status == RequestStatus.Approved ? "approved" : "rejected";
        }

        public async Task<AppResponse<SubPortfolioRequestDetailsModel>> GetDetails(string requestId)
        {
            if (string.IsNullOrWhiteSpace(requestId))
                throw new ValidationException("RequestId is required");

            var record = await _requestRepo.GetBy(x => x.RequestId == requestId && !x.Deleted);
            if (record == null)
                throw new ValidationException("Request not found");

            var model = new SubPortfolioRequestDetailsModel
            {
                Id = record.Id,
                RequestId = record.RequestId,
                Request = record.Request,
                RequestType = record.RequestType,
                InitiatorId = record.InitiatorId,
                InitiatorName = record.InitiatorName,
                RequestStatus = record.RequestStatus,
                MetaInfo = record.MetaInfo,
                LastComment = record.LastComment,
                SubPortfolioId = record.SubPortfolioId,
                RecentlyUpdated = record.RecentlyUpdated,
                RecentlyUpdatedMeta = record.RecentlyUpdatedMeta,
                Reason = record.Reason,
                Created_At = record.Created_At,
                Updated_At = record.Updated_At,
                Created_By = record.Created_By,
                Created_By_Id = record.Created_By_Id,
                Created_By_Branch = record.Created_By_Branch,
                Created_By_BranchName = record.Created_By_BranchName,
                Approved_By = record.Approved_By,
                Approved_By_Id = record.Approved_By_Id,
                Approved_By_Branch_Id = record.Approved_By_Branch_Id,
                Approved_By_BranchName = record.Approved_By_BranchName,
                ApprovedOn = record.ApprovedOn,
                Department = record.Department
            };

            return new AppResponse<SubPortfolioRequestDetailsModel>(model, "Sub-portfolio request details retrieved successfully", null);
        }

        public async Task<AppResponse<SubPortfolioRequestListResponse>> GetAll(GetSubPortfolioRequestFilter filter, AppUser user)
        {
            var records = await _requestRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam == null)
                {
                    records = records.Where(
                        c => c.Request.ToLower().Contains(filter.Search.ToLower()) ||
                        c.RequestId.ToLower().Contains(filter.Search.ToLower()) ||
                        c.InitiatorName.ToLower().Contains(filter.Search.ToLower())
                    ).AsQueryable();
                }
                else
                {
                    switch (filter.FilterParam)
                    {
                        case SubPortfolioRequestFilterParam.RequestName:
                            records = records.Where(
                                c => c.Request.ToLower().Contains(filter.Search.ToLower())
                            ).AsQueryable();
                            break;

                        case SubPortfolioRequestFilterParam.RequestId:
                            records = records.Where(
                                c => c.RequestId.ToLower().Contains(filter.Search.ToLower())
                            ).AsQueryable();
                            break;

                        case SubPortfolioRequestFilterParam.InitiatorName:
                            records = records.Where(
                                c => c.InitiatorName.ToLower().Contains(filter.Search.ToLower())
                            ).AsQueryable();
                            break;

                        case SubPortfolioRequestFilterParam.SubPortfolioName:
                            records = records.Where(
                                c => c.Request.ToLower().Contains(filter.Search.ToLower())
                            ).AsQueryable();
                            break;
                    }
                }
            }

            records = GenericFilters<SubPortfolioRequest>
                .ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.RequestType_In != null && filter.RequestType_In.Any())
                records = records.Where(c => filter.RequestType_In.Contains(c.RequestType));

            if (filter.Initiator_In != null && filter.Initiator_In.Any())
                records = records.Where(c => filter.Initiator_In.Contains(c.InitiatorId));

            if (filter.Start_Date != null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date != null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            // Summary must be computed before Status_In narrows the query below — otherwise
            // filtering the list to one status would collapse every other status's count to zero.
            var summary = new Dictionary<string, int>
            {
                { "InReview", records.Count(c => c.RequestStatus == RequestStatus.InReview) },
                { "Draft", records.Count(c => c.RequestStatus == RequestStatus.Draft) },
                { "Approved", records.Count(c => c.RequestStatus == RequestStatus.Approved) },
                { "InIssue", records.Count(c => c.RequestStatus == RequestStatus.InIssue) }
            };

            if (filter.Status_In != null && filter.Status_In.Any())
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));

            var count = records.Count();
            var pagedData = records.GetPaginatedReponseAsync(filter.Page, filter.Page_Size);

            var pagedResponse = new PagedResponse<IReadOnlyList<SubPortfolioRequest>>("Success", pagedData, count, filter.Page, filter.Page_Size);
            
            var response = new SubPortfolioRequestListResponse
            {
                Data = pagedResponse,
                Summary = summary
            };

            return new AppResponse<SubPortfolioRequestListResponse>(response, "Sub-portfolio requests retrieved successfully", null);
        }

        private async Task<bool> HasActivePositions(Guid subPortfolioId)
        {
            // Check if there are any active positions (bookings with non-zero position)
            var query = await _repoBooking.GetAllQueryable(x => 
                x.SubPortfolioId == subPortfolioId && 
                !x.Deleted &&
                x.Position != 0);

            return query.Any();
        }
    }
}

