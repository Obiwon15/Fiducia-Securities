using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Notifications.EmailSender;
using RetailCore_Securities_Management.Service.Features.PermissionFeature;
using RetailCore_Securities_Management.Service.Features.UserFeature;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.NotificationFeature
{
    public class NotifierService : INotifierService
    {
        private readonly IGenericRepository<ProductRequest> _repo;
        private readonly IUserService _userService;
        //private readonly INotificationService _notificationService;
        private readonly IPermissionService _permissionService;
        private readonly IEmailService _emailService;
        public NotifierService(IGenericRepository<ProductRequest> repo, IUserService userService, IPermissionService permissionService, IEmailService emailService)
        {
            _repo = repo;
            _userService = userService;
            _permissionService = permissionService;
            _emailService = emailService;
        }
        public async Task<string> GetPendingRequestSummary(AppUser user, string token)
        {
            var userInfo = await _userService.GetUser(Guid.Parse(user.UserId), token);
            if (userInfo == null)
                throw new ValidationException("Unable to look up user info");

            var hasinnitiatorpermission = await _permissionService.HasPermission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT, token, user.UserId, false);
            if (hasinnitiatorpermission)
            {
                var getUser = await _userService.GetUser(Guid.Parse(user.UserId), token);
                var pendingIssue = await GetPendingInIssue(userInfo.last_login.Value);

                // Invoke email service
                await _emailService.SendEmailAsync(
                    getUser.email,
                    $"Pending Request Issue Update",
                    $"{pendingIssue}");

                return pendingIssue;
            }

            var hasactivationpermission = await _permissionService.HasPermission(InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS, token, user.UserId, false);
            if (hasactivationpermission)
            {
                var getUser = await _userService.GetUser(Guid.Parse(user.UserId), token);
                var pendingRequest = await GetPendingRequest(userInfo.last_login.Value);

                // Invoke email service
                await _emailService.SendEmailAsync(
                    getUser.email,
                    $"Pending Request Issue Update",
                    $"{pendingRequest}");

                return pendingRequest;
            } 

            var hasauthorizepermission = await _permissionService.HasPermission(InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS, token, user.UserId, false);
            if (hasauthorizepermission)
            {
                var getUser = await _userService.GetUser(Guid.Parse(user.UserId), token);
                var pendingRequest = await GetPendingRequest(userInfo.last_login.Value);

                // Invoke email service
                await _emailService.SendEmailAsync(
                    getUser.email,
                    $"Pending Request Issue Update",
                    $"{pendingRequest}");

                return pendingRequest;
            }

            var genUser = await _userService.GetUser(Guid.Parse(user.UserId), token);
            var genPendingRequest = await GetPendingRequest(userInfo.last_login.Value);

            // Invoke email service
            await _emailService.SendEmailAsync(
                genUser.email,
                $"Pending Request Issue Update",
                $"{genPendingRequest}");

            return genPendingRequest;

        }

        private async Task<string> GetPendingRequest(DateTime from)
        {
            var toReview = await _repo.Count(c => c.RequestStatus == RequestStatus.InReview && c.Updated_At > from.ToUniversalTime() && c.Updated_At <= DateTime.Now.ToUniversalTime());
            var message = $"You have {toReview} requests to review";
            return message;
        }

        private async Task<string> GetPendingInIssue(DateTime from)
        {
            var InIssue = await _repo.Count(c => c.RequestStatus == RequestStatus.InIssue && c.Updated_At > from.ToUniversalTime() && c.Updated_At <= DateTime.Now.ToUniversalTime());
            var message = $"You have {InIssue} requests in issue to review";
            return message;
        }

        //private async Task<List<string>> GetUsersEmails(string permission, string token)
        //{
        //    var userslist = await _userService.GetUsers(new UserListFilter() { permission = permission }, token);

        //    List<UserInfoModel> users = (List<UserInfoModel>)userslist;
        //    var emails = (from m in users
        //                  select m.email).ToList();

        //    return emails;
        //}

        private async Task<(List<string> Emails, List<string> UserIds)> GetUsersEmailsAndIds(string permission, string token)
        {
            var userslist = await _userService.GetUsers(new UserListFilter() { permission = permission }, token);

            List<UserInfoModel> users = (List<UserInfoModel>)userslist;
            var emails = users.Select(m => m.email).ToList();
            var userIds = users.Select(m => m.id).ToList();

            return (emails, userIds);
        }


        //public async Task SendWithNoficationService(string permission, string token)
        //{
        //    var emails = await GetUsersEmails(permission, token);
        //    var model = new NewNotificationModel();
        //    // model.
        //}

        //public async Task SendWithNoficationService(string permission, string token)
        //{
        //    var (emails, userIds) = await GetUsersEmailsAndIds(permission, token);

        //    var model = new NewNotificationModel
        //    {
        //        RecipientEmails = emails,
        //        UserIds = userIds,
        //        Subject = "Pending Investment Requests",
        //        Message = "You have pending investment requests to review."
        //    };

        //    await _notificationService.SendEmailAsync(model);
        //    await _notificationService.SendInAppNotificationAsync(model);
        //}
    }
}
