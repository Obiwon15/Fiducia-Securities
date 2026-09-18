using DocumentFormat.OpenXml.VariantTypes;
using DocumentFormat.OpenXml.Wordprocessing;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature
{
    public partial class CustomerPortfolioService : ICustomerPortfolioService
    {
        private readonly IGenericRepository<CustomerPortfolio> _customerRepo;
        private readonly IGenericRepository<CustomerPortfolioRequest> _repoRequest;
        private readonly IGenericRepository<SubAccount> _repoSubAccount;
        private readonly IGenericRepository<SubAccountRequest> _repoSubAccountRequest;
        private readonly IGenericRepository<SecurityTransaction> _repoSecurityTransaction;
        private readonly IPortfolioActivityLogService _activitylogService;

        public CustomerPortfolioService(
            IGenericRepository<CustomerPortfolio> customerRepo,
            IGenericRepository<CustomerPortfolioRequest> repoRequest,
            IGenericRepository<SubAccount> repoSubAccount,
            IGenericRepository<SubAccountRequest> repoSubAccountRequest,
            IGenericRepository<SecurityTransaction> repoSecurityTransaction,
            IPortfolioActivityLogService activitylogService)
        {
            _customerRepo = customerRepo;
            _repoRequest = repoRequest;
            _repoSubAccount = repoSubAccount;
            _repoSubAccountRequest = repoSubAccountRequest;
            _repoSecurityTransaction = repoSecurityTransaction;
            _activitylogService = activitylogService;
        }

        public async Task<AppResponse<Guid>> AddCustomerPortfolio(CustomerPortfolioModel model, AppUser user)
        {
            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Create, "Creation", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }

            if (model.IsSubAccount)
                throw new ValidationException("Use the sub-account endpoint to create a sub-account");

            var result = await SaveRequest(model, RequestType.Create, "Create", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<Guid>> AddSubAccount(AddSubAccountModel model, AppUser user)
        {
            var parentPortfolio = await _customerRepo.GetByIdAsync(model.CustomerPortfolioId);
            if (parentPortfolio is null)
                throw new ValidationException("Customer portfolio not found");

            // Validate AccountNumber is present (belt-and-suspenders alongside the DTO attribute)
            if (string.IsNullOrWhiteSpace(model.AccountNumber))
                throw new ValidationException("Account Number is required");

            // A pending (InReview) request for the same name under the same portfolio is also a duplicate
            var subAccountExists = await _repoSubAccount.GetBy(s =>
                s.Name.ToLower().Trim() == model.Name.ToLower().Trim() &&
                s.CustomerPortfolioId == parentPortfolio.Id);
            if (subAccountExists is not null)
                throw new ValidationException($"A sub-account with the name '{model.Name}' already exists.");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            var request = new SubAccountRequest();
            CustomerPortfolioMappers.SubAccountRequestMapping(model, parentPortfolio, RequestType.Create, "Creation", user, options, request);

            // Submit for authorizer review — no SubAccount entity is created at this stage
            request.RequestStatus = RequestStatus.Approved; 

            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_Branch_Id = user.BranchCode;
            request.Approved_By_BranchName = user.BranchName;
            request.ApprovedOn = DateTime.UtcNow;

            await _repoSubAccountRequest.AddAsync(request);

            var subAccount = CustomerPortfolioMappers.BuildSubAccount(model, request.RequestId);
            subAccount.CustomerPortfolioId = parentPortfolio.Id;
            subAccount.Created_By = user.FullName;
            subAccount.Created_By_Id = user.UserId;
            subAccount.Created_By_Branch = user.Branch;
            subAccount.Created_By_BranchName = user.BranchName;
            subAccount.ApprovedOn = DateTime.UtcNow;
            subAccount.Approved_By = user.FullName;
            subAccount.Approved_By_Id = user.UserId;
            subAccount.Approved_By_Branch_Id = user.BranchCode;
            subAccount.Approved_By_BranchName = user.BranchName;

            await _repoSubAccount.AddAsync(subAccount);

            await _activitylogService.AddLog(new()
            {
                Description = $"Sub-account was created for '{model.Name}' by {user.FullName}.",
                CustomerPortfolioId = parentPortfolio.Id,
                CustomerPortfolioRequestId = request.RequestId
            });

            return new AppResponse<Guid>(subAccount.Id, "Sub account created successfully", null);
        }

        public async Task<AppResponse<Guid>> EditSubAccount(AddSubAccountModel model, Guid id, AppUser user)
        {
            var subAccount = await _repoSubAccount.GetByIdAsync(id);
            if (subAccount is null)
                throw new ValidationException("Customer portfolio not found");

            var parentPortfolio = await _customerRepo.GetByIdAsync(model.CustomerPortfolioId);
            if (parentPortfolio is null)
                throw new ValidationException("Customer portfolio not found");

            // Validate AccountNumber is present (belt-and-suspenders alongside the DTO attribute)
            if (string.IsNullOrWhiteSpace(model.AccountNumber))
                throw new ValidationException("Account Number is required");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            var request = await _repoSubAccountRequest.GetByIdAsync(subAccount.RequestId);
            if (request is not null)
            {
                CustomerPortfolioMappers.SubAccountRequestMapping(model, parentPortfolio, RequestType.Modify, "Modification", user, options, request);

                // Submit for authorizer review — no SubAccount entity is created at this stage
                request.RequestStatus = RequestStatus.Approved;

                request.Approved_By = user.FullName;
                request.Approved_By_Id = user.UserId;
                request.Approved_By_Branch_Id = user.BranchCode;
                request.Approved_By_BranchName = user.BranchName;
                request.ApprovedOn = DateTime.UtcNow;

                await _repoSubAccountRequest.UpdateAsync(request);
            }

            subAccount.Name = model.Name;
            subAccount.Description = model.Description;
            subAccount.Currency = model.Currency;
            subAccount.Amount = model.Amount;
            subAccount.AccountNumber = model.AccountNumber;
            subAccount.CustomerPortfolioId = parentPortfolio.Id;
            subAccount.Created_By = user.FullName;
            subAccount.Created_By_Id = user.UserId;
            subAccount.Created_By_Branch = user.Branch;
            subAccount.Created_By_BranchName = user.BranchName;
            subAccount.Updated_At = DateTime.UtcNow;
            subAccount.Approved_By = user.FullName;
            subAccount.Approved_By_Id = user.UserId;
            subAccount.Approved_By_Branch_Id = user.BranchCode;
            subAccount.Approved_By_BranchName = user.BranchName;

            await _repoSubAccount.UpdateAsync(subAccount);

            await _activitylogService.AddLog(new()
            {
                Description = $"Sub-account {model.Name} was updated by {user.FullName}.",
                CustomerPortfolioId = parentPortfolio.Id,
                CustomerPortfolioRequestId = subAccount.RequestId
            });

            return new AppResponse<Guid>(subAccount.Id, "Sub account updated successfully", null);
        }

        public async Task<AppResponse<Guid>> EditCustomerPortfolio(Guid custprotId, CustomerPortfolioModel model, AppUser user)
        {
            var custportfolio = await _customerRepo.GetByIdAsync(custprotId);
            if (custportfolio is null)
                throw new ValidationException("Portfolio not found");

            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(custprotId, model, RequestType.Modify, "Modification", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveEditRequest(custportfolio, model, RequestType.Modify, "Modification", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        private async Task<(bool status, string message, CustomerPortfolioRequest data)> SaveDraftRequest(Guid? customerportfolioId, CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            CustomerPortfolioRequest request = await GetOrCreateCustomerPortfolioRequest(model);
            request.CustomerPortfolioId = customerportfolioId;
            CustomerPortfolioMappers.RequestMapping(model, requestType, actiontype, user, options, request);

            // Save sub-accounts as draft
            //if (model.IsSubAccount == true)
            //{
            //    SubAccount subAccount = new()
            //    {
            //        CustomerPortfolioId = model.CustomerPortfolioId,
            //        Name = model.SubName,
            //        Description = model.SubDescription,
            //    };
            //    await _repoSubAccount.AddAsync(subAccount);

            //    //request.MetaInfo = JsonSerializer.Serialize(model, options);
            //}

            if (model.RequestId is null)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            return (true, "Request saved as draft", request);
        }


        private async Task<CustomerPortfolioRequest> GetOrCreateCustomerPortfolioRequest(CustomerPortfolioModel model)
        {
            CustomerPortfolioRequest request = null;
            if (model.RequestId is null)
            {
                request = await _repoRequest.GetBy(x => x.CustomerNumber == model.CustomerNumber && !model.IsSubAccount);
                if (request is not null)
                    throw new ValidationException("This customer already has a portfolio request!");

                request = new CustomerPortfolioRequest();
            }
            else
            {
                request = await _repoRequest.GetByIdAsync(model.RequestId.Value);
                if (request is null)
                    throw new ValidationException("Request not found");
            }

            return request;
        }

        private async Task<(bool status, string message, CustomerPortfolioRequest data)> SaveRequest(CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            CustomerPortfolioRequest request = await GetOrCreateCustomerPortfolioRequest(model);

            CustomerPortfolioMappers.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;

            var existingportfolio = await _customerRepo.GetBy(c=> (c.CustomerId == model.CustomerId && !model.IsSubAccount) || c.AccountNumber == model.AccountNumber);
            if (existingportfolio is not null)
            {
                throw new ValidationException("This customer already has a portfolio");
            }
            //await VerifyCustomerName(new() { FirstName = model.FirstName, LastName = model.LastName });

            CustomerPortfolio customerportfolio = new();
            customerportfolio.MaptoCustomerPortfolio(model);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            string description = $"Portfolio {actiontype} submitted for {customerportfolio.FirstName} {customerportfolio.LastName} by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                // Super admin: create AND auto-approve in one step (maker-checker bypass — mirrors the
                // modify path in SaveEditRequest and the checker-side ApproveCreation). MetaInfo was
                // already set on the request by RequestMapping above.
                CustomerPortfolioMappers.RequestApprovalMapping(user, request); // request -> Approved + approver fields
                description = $"Portfolio created and approved for {customerportfolio.FirstName} {customerportfolio.LastName} by {user.FullName}";

                customerportfolio.RequestId = request.Id;
                customerportfolio.ApprovedOn = DateTime.UtcNow;
                customerportfolio.Approved_By = user.FullName;
                customerportfolio.Approved_By_Id = user.UserId;
                customerportfolio.Approved_By_Branch_Id = user.BranchCode;
                customerportfolio.Created_By = user.FullName;
                customerportfolio.Created_By_Id = user.UserId;
                customerportfolio.Created_By_BranchName = user.BranchName;
                customerportfolio.Created_At = DateTime.UtcNow;
                customerportfolio.PortfolioCode = await GeneratePortfolioCode(customerportfolio.FirstName, customerportfolio.LastName);

                await _customerRepo.AddAsync(customerportfolio);

                request.CustomerPortfolioId = customerportfolio.Id;
                await _repoRequest.UpdateAsync(request);
                await _activitylogService.AddLog(new() { Description = description, CustomerPortfolioId = customerportfolio.Id, CustomerPortfolioRequestId = request.Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize(model, options);
                request.RequestStatus = RequestStatus.InReview;
                await _repoRequest.UpdateAsync(request);
                await _activitylogService.AddLog(new() { Description = description, CustomerPortfolioId = null, CustomerPortfolioRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }


        private async Task<(bool status, string message, CustomerPortfolioRequest data)> SaveEditRequest(CustomerPortfolio custportfolio, CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            CustomerPortfolioRequest request = await GetOrCreateCustomerPortfolioRequest(model);

            CustomerPortfolioMappers.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;

            var description = "";

            await VerifyCustomerName(new() { FirstName = model.FirstName, LastName = model.LastName});
            if (model.RequestId == null)
            {
                var existingportfolio = await _customerRepo.GetBy(c => (c.CustomerId == model.CustomerId && !model.IsSubAccount) || c.AccountNumber == model.AccountNumber);
                if (existingportfolio is not null)
                {
                    throw new ValidationException("This customer already has a portfolio");
                }
            }
            //await VerifyCustomerName(new() { FirstName = model.FirstName, LastName = model.LastName});
            await VerifyCustomerName(new() { FirstName = model.FirstName, LastName = model.LastName, Id = custportfolio.Id });
            custportfolio.MaptoCustomerPortfolio(model);

            // product.Id = productId;
            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);


            if (user.Is_Super.ToLower() == "true")
            {
                CustomerPortfolioMappers.RequestApprovalMapping(user, request);
                description = $"Portfolio modification submitted and approved for {custportfolio.FirstName} {custportfolio.LastName} by {user.FullName}";

                request.CustomerPortfolioId = custportfolio.Id;
                custportfolio.RequestId = request.Id;
                await _repoRequest.UpdateAsync(request);

                await _customerRepo.UpdateAsync(custportfolio);
                await _activitylogService.AddLog(new() { Description = description, CustomerPortfolioId = custportfolio.Id, CustomerPortfolioRequestId = request.Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<CustomerPortfolioModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                description = $"Portfolio {actiontype} submitted for {model.FirstName} {model.LastName} by {user.FullName}";
                await _repoRequest.UpdateAsync(request);
                await _activitylogService.AddLog(new() { Description = description, CustomerPortfolioId = custportfolio.Id, CustomerPortfolioRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }


        public async Task<AppResponse<bool>> VerifyCustomerName(VerifyCustomerPortfolioModel model)
        {
            // A customer is identified by their FULL name, so match on FirstName AND LastName (an OR match
            // would wrongly block anyone merely sharing a first or last name). Materialise and check for an
            // actual matching record — GetAllQueryable returns a query object that is never null, so the
            // previous `records != null` guard threw on EVERY call, breaking customer-portfolio edits.
            var records = await _customerRepo.GetAllQueryable(c => c.FirstName == model.FirstName && c.LastName == model.LastName);

            if (model.Id is not null)
                records = records.Where(c => c.Id != model.Id);

            var record = records.FirstOrDefault();

            if (record is not null)
                throw new ValidationException("This customer already has a portfolio");

            return new AppResponse<bool>(true, "Name is Available");
        }


        //public async Task<AppResponse<bool>> VerifyCustomerName(VerifyCustomerPortfolioModel model)
        //{
        //    var records = await _customerRepo.GetAllQueryable(c => c.FirstName == model.FirstName || c.LastName == model.LastName);


        //    if (records != null)
        //        throw new ValidationException("This customer already has a portfolio");

        //    return new AppResponse<bool>(true, "Name is Available");
        //}


        private async Task<string> GeneratePortfolioCode(string firstName, string lastName)
        {
            int count = await _customerRepo.Count(c => true); // Count all entries in the CustomerPortfolio table
            // Take the first 3 letters of each name, padding short/empty names so a name under 3 chars
            // (or null) never throws ArgumentOutOfRangeException from Substring on the super auto-approve path.
            static string Seg(string s) => (s ?? string.Empty).Trim().PadRight(3, 'X').Substring(0, 3).ToUpper();
            return $"{Seg(firstName)}{Seg(lastName)}{count + 1:D4}";
        }
    }
}
