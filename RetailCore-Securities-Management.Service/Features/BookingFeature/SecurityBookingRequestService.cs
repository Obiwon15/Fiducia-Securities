using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingRequestService : ISecurityBookingRequestService
    {
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepository;
        private readonly IGenericRepository<SecurityBookingRequest> _repo;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly IAccountEntry _accountingEntry;
        private readonly IBondCalculationService _calculator;
        private readonly IGenericRepository<SecurityTransaction> _repoTransaction;

        public SecurityBookingRequestService(IGenericRepository<SecurityBooking> securityBookingRepository, IGenericRepository<SecurityBookingRequest> securityBookingRequestRepository, ISecurityActivityLogService activitylogService, IGenericRepository<Product> repoProduct, IAccountEntry accountingEntry, IBondCalculationService calculator, IGenericRepository<SecurityTransaction> repoTransaction)
        {
            _securityBookingRepository = securityBookingRepository;
            _repo = securityBookingRequestRepository;
            _activitylogService = activitylogService;
            _repoProduct = repoProduct;
            _accountingEntry = accountingEntry;
            _calculator = calculator;
            _repoTransaction = repoTransaction;
        }

        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {
            var record = await _repo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request with id not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You can't delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _repo.UpdateAsync(record);

            return new AppResponse<bool>(true, "Request has been deleted", null);
        }

        public async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user, string token)
        {
            var record = await _repo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(record.RequestStatus)}");

            var oldRecordValue = record;

            BookingMapper.RequestApprovalMapping(user, record);
            record.Updated_At = DateTime.UtcNow;

            switch (record.RequestType)
            {
                case RequestType.Create:
                    await ApproveCreation(record, user, token);
                    break;
                case RequestType.Modify:
                    await ApproveModification(record, user);
                    break;
            }

            return new AppResponse<bool>(true, $"Booking {record.RequestType.ToString()} approved", null);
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

            rejectrecord.RecentlyUpdatedMeta = model.RecentlyUpdatedMeta;
            rejectrecord.RecentlyUpdated = true;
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

            if (rejectrecord.RequestType == RequestType.Create)
                rejectmsg = $"Security booking creation rejected by {user.FullName} {routemsg}";

            if (rejectrecord.RequestType == RequestType.Modify)
                rejectmsg = $"Security booking modification rejected by {user.FullName} {routemsg}";

            rejectrecord.LastComment = rejectmsg;
            await _repo.UpdateAsync(rejectrecord);

            await _activitylogService.AddLog(new() { Description = rejectmsg, SecurityBookingId = rejectrecord?.SecurityBookingId, SecurityBookingRequestId = rejectrecord.Id });

            return new AppResponse<bool>(true, $"Security booking {rejectrecord.RequestType.ToString()} rejected", null);
        }

        private async Task ApproveCreation(SecurityBookingRequest request, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            if (model.ProductId is null)
                throw new ValidationException("No product selected");



            SecurityBooking securityBooking = new();
            securityBooking.MapToBooking(model);

            var product = await _repoProduct.GetByIdAsync(securityBooking.ProductId);
            if (product is null)
                throw new ValidationException("Product selected for this booking not found");

            securityBooking.SecurityCode = product.SecurityCode;
            securityBooking.SecurityName = product.SecurityName;
            securityBooking.Issuer = product.Issuer;

            var description = "";
            bool existed = false;

            var existingSecurity = await _securityBookingRepository.GetBy(c => c.SecurityCode == product.SecurityCode);
            if (existingSecurity is null)
            {
                description = $"Security booking created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Created_By = request.Created_By;
                securityBooking.Created_By_Id = request.Created_By_Id;
                securityBooking.Created_By_Branch = request.Created_By_Branch;
                securityBooking.Created_By_BranchName = request.Created_By_BranchName;
                securityBooking.SecurityBookingRequestId = request.Id;
                securityBooking.ApprovedOn = DateTime.UtcNow;
                securityBooking.Approved_By = user.FullName;
                securityBooking.Approved_By_Id = user.UserId;
                securityBooking.Approved_By_Branch_Id = user.BranchCode;
                
            }
            else
            {
                existed = true;
                securityBooking = existingSecurity;
            }
           


          
            // securityBooking.FirstSettlementDate= DateTime.Now.Date


            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = model.Price,
                FaceValue = model.FaceValue,
                CouponRate = product.CouponRate,
                Interval = product.CouponFrequency,

                ValueDate = model.ValueDate,
                MaturityDate = product.MaturityDate,

            }).Data;

            model.AccruedInterest = calc.AccruedInterest;
            model.DirtyPrice = calc.DirtyPrice;
            model.Yield = calc.YieldRate;
            model.Consideration = calc.BondConsideration;

            SecurityTransaction st = new();

            st.AccruedInterest = calc.AccruedInterest;
            st.BookingType = securityBooking.BookingType;
            st.BookingTransactionType = model.BookingTransactionType;
            st.Consideration = calc.BondConsideration;
            st.ValueDate = model.ValueDate;
            st.TradeDate = model.TradeDate.Value;
            st.CustodyFee = model.CustodyFee;
            st.DirtyPrice = calc.DirtyPrice;
            st.FMDQCharge = model.FMDQCharge;
            st.WithHoldingTax = model.WithHoldingTax;
            st.Yield = calc.YieldRate;
            st.Price = model.Price.Value;
            st.FaceValue = model.FaceValue;
            st.SecurityCode = product.SecurityCode;
            st.SecurityName = product.SecurityName;

            st.Currency = product.Currency;
            if (model.BookingType == BookingType.Customer)
            {
                st.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                st.SubAccountId = securityBooking.SubAccountId?.ToString();
            }
            else
            {
                st.OwnerId = securityBooking.CounterPartyId;
            }


            if (!existed )
            {
                if (model.DirtyPrice is null)
                    throw new ValidationException("Dirty price is null");
                if (model.AccruedInterest is null)
                    throw new ValidationException("Accrued interest is null");
                if (model.Price is null)
                    throw new ValidationException("Price is null");

                if (model.BookingType == BookingType.CouterParty)
                {
                    securityBooking.FaceValue = model.FaceValue;
                    securityBooking.Position = model.FaceValue;
                    securityBooking.Consideration = model.Consideration;
                }
                else
                {
                    securityBooking.FaceValue -= model.FaceValue;
                    securityBooking.Position -= model.FaceValue;
                    securityBooking.Consideration -= model.Consideration;
                }
                securityBooking.Price = model.Price.Value;
                securityBooking.DirtyPrice = model.DirtyPrice.Value;
                securityBooking.AccruedInterest = model.AccruedInterest.Value;

                await _securityBookingRepository.AddAsync(securityBooking);
                request.SecurityBookingId = securityBooking.Id;
            }
            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;
                await _securityBookingRepository.UpdateAsync(securityBooking);
            }


            request.RequestStatus = RequestStatus.Approved;

            switch (model.BookingTransactionType)
            {
                case BookingTransactionType.Buy:

                    if (existingSecurity is null)
                    {
                        try
                        {
                            await _accountingEntry.LongBuy(securityBooking.Id, request.Id, user, token);
                            
                        }
                        catch (Exception)
                        {
                            securityBooking.Deleted = true;
                            securityBooking.Deleted_At = DateTime.UtcNow;
                            await _securityBookingRepository.UpdateAsync(securityBooking);
                            throw;
                        }

                        // securityBooking.LongBuyBalancing(st);
                        break;
                    }

                    if (existingSecurity.FaceValue < 0)
                    {
                        var newFaceValue = existingSecurity.FaceValue + securityBooking.FaceValue;
                        if (newFaceValue < 0)
                        {
                            await _accountingEntry.ShortBuy(securityBooking.Id, request.Id, user, st.ValueDate, st.Price, st.FaceValue, 0, token);
                            securityBooking.ShortBuyBalancing(st);
                            break;

                        }
                        if (newFaceValue > 0)
                        {
                            await _accountingEntry.OverBuyingTopUp(securityBooking.Id, request.Id, user, st.ValueDate, st.FaceValue, st.Price, 0, token);
                            securityBooking.OverBuyingTopUpBalancing(st);

                            break;
                        }
                    }
                    else
                    {
                        await _accountingEntry.TopUp(securityBooking.Id, request.Id, user, DateOnly.FromDateTime(DateTime.Now.Date), st.FaceValue, st.Price, token);
                        securityBooking.TopUpBalancing(st);
                        break;
                    }

                    await _securityBookingRepository.UpdateAsync(securityBooking);



                    break;
                case BookingTransactionType.Sell:
                    if (existingSecurity is null)
                    {
                        await _accountingEntry.ShortSale(securityBooking.Id, request.Id, st.FaceValue, st.Consideration, st.Price, user, token);
                        securityBooking.ShortSellBalancing(st);
                        break;
                    }
                    else
                    {
                        var newfacevalue = existingSecurity.FaceValue - st.FaceValue;
                        if (newfacevalue < 0)
                        {
                            //over sell a long position
                            await _accountingEntry.OverSell(securityBooking.Id, request.Id, st.FaceValue, st.Consideration, st.Price, 0, user, token);
                            securityBooking.OverSellBalancing(st);
                            break;
                        }

                        else
                        {
                            await _accountingEntry.LongplusSell(securityBooking.Id, request.Id, user, st.FaceValue, st.Consideration, st.Price, 0, token);
                            securityBooking.LongSellBalancing(st);
                        }
                    }

                    break;
                default:
                    break;
            }

            await _repo.UpdateAsync(request);

            st.SecurityBookingId = securityBooking.Id;
            st.SecurityBookingRequestId = request.Id;
            await _repoTransaction.AddAsync(st);
            await _securityBookingRepository.UpdateAsync(securityBooking);
            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id });

        }

        private async Task ApproveModification(SecurityBookingRequest request, AppUser user)
        {
            if (request.SecurityBookingId is null)
                throw new ValidationException("No security booking attached to this request");

            var securityBooking = await _securityBookingRepository.GetByIdAsync(request.SecurityBookingId.Value);
            if (securityBooking is null)
                throw new ValidationException("Security booking not found");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            securityBooking.MapToBooking(model);

            var description = $"{securityBooking.BookingType.ToString()} modification approved by {user.FullName}";
            request.LastComment = description;
            request.RequestStatus = RequestStatus.Approved;

            await _securityBookingRepository.UpdateAsync(securityBooking);
            await _repo.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id });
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
