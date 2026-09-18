using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature
{
    public static class CustomerPortfolioMappers
    {
        public static CustomerPortfolio MaptoCustomerPortfolio(this CustomerPortfolio customer, CustomerPortfolioModel model)
        {
            if (customer == null)
            {
                throw new ArgumentNullException("customer portfolio cannot be null");
            }

            customer.AccountName = model.AccountName;
            customer.AccountNumber = model.AccountNumber;
            customer.PhoneNumber = model.PhoneNumber;
            customer.KYCStatus = model.KYCStatus;
            customer.Status = model.Status;
            customer.CurrentBalance = model.CurrentBalance;
            customer.CustomerBVN = model.CustomerBVN;
            customer.CustomerId = model.CustomerId;
            customer.CustomerType = model.CustomerType;
            customer.FirstName = model.FirstName;
            customer.LastName = model.LastName;
            customer.OtherName = model.OtherName;
            customer.Signature = model.Signature;
            customer.AccountId = model.AccountId;
            customer.RequestId = model.RequestId ?? Guid.NewGuid();
            customer.CustomerNumber = model.CustomerNumber; 

            return customer;
        }

        public static CustomerPortfolio MaptoSubAccount(this CustomerPortfolio customer, CustomerPortfolioModel model)
        {
            if (customer == null)
            {
                throw new ArgumentNullException("customer portfolio cannot be null");
            }

            customer.AccountName = model.AccountName;
            customer.AccountNumber = model.AccountNumber;
            customer.PhoneNumber = model.PhoneNumber;
            customer.KYCStatus = model.KYCStatus;
            customer.Status = model.Status;
            customer.CurrentBalance = model.CurrentBalance;
            customer.CustomerBVN = model.CustomerBVN;
            customer.CustomerId = model.CustomerId;
            customer.CustomerType = model.CustomerType;
            customer.FirstName = model.FirstName;
            customer.LastName = model.LastName;
            customer.OtherName = model.OtherName;
            customer.Signature = model.Signature;
            customer.Amount = model.Amount;
            customer.Currency = model.Currency;
            customer.IsSubAccount = model.IsSubAccount;
            customer.SubDescription = model.SubDescription;
            customer.SubName = model.SubName;


            return customer;
        }

        public static void RequestMapping(CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, CustomerPortfolioRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<CustomerPortfolioModel>(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.Request = $"{actiontype} of {model.AccountName} portfolio";
            request.Department = user.Department;
            request.CustomerName = model.AccountName;
            request.CustomerId = model.CustomerId;
            request.AccountId = model.AccountId;
            request.RequestId = model.RequestId ?? Guid.NewGuid();
            request.CustomerNumber = model.CustomerNumber;
            request.CustomerRequestNumber = GenerateCustomerRequestNumber();
        }

        //public static void RequestSubAccountMapping(SubAccountModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, CustomerPortfolioRequest request)
        //{
        //    request.InitiatorId = Guid.Parse(user.UserId);
        //    request.InitiatorName = user.FullName;
        //    request.Created_By = user.FullName;
        //    request.Created_By_Id = user.UserId;
        //    request.Created_By_Branch = user.Branch;
        //    request.Created_By_BranchName = user.BranchName;
        //    request.RequestType = requestType;
        //    request.MetaInfo = JsonSerializer.Serialize<SubAccountModel>(model, options);
        //    request.RequestStatus = RequestStatus.Draft;
        //    request.Request = $"{actiontype} of {model.Name} sub account";

        //}

        public static void SubAccountRequestMapping(AddSubAccountModel model, CustomerPortfolio parentPortfolio, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, SubAccountRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<AddSubAccountModel>(model, options);
            // Status is set by the caller — InReview on submission, Approved on authorizer action
            request.Request = $"{actiontype} of {model.Name} sub account";
            request.Department = user.Department;
            request.CustomerName = parentPortfolio.AccountName;
            request.CustomerId = parentPortfolio.CustomerId;
            request.AccountId = parentPortfolio.AccountId;          // core-banking internal ID from parent
            request.AccountNumber = model.AccountNumber;             // CASA account selected at submission
            request.RequestId = RequestType.Modify == requestType ? request.RequestId : Guid.NewGuid();
            request.CustomerPortfolioId = parentPortfolio.Id;
        }

        public static SubAccount BuildSubAccount(AddSubAccountModel model, Guid requestId)
        {
            return new SubAccount
            {
                Name = model.Name,
                Description = model.Description,
                Currency = model.Currency,
                Amount = model.Amount,
                RequestId = requestId,
                AccountNumber = model.AccountNumber,   // CASA default trading account
            };
        }

        public static void RequestApprovalMapping(AppUser user, CustomerPortfolioRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Approved_By_Branch_Id = user.Branch;
            request.ApprovedOn = DateTime.UtcNow;
            request.LastComment = request.RequestType switch
            {
                RequestType.Create => "Customer Portfolio creation Approved",
                RequestType.Modify => "Customer Portfolio modification Approved",
                _ => "Customer Portfolio request Approved"
            };
        }

        private static string GenerateCustomerRequestNumber()
        {
            return "CPR-" + DateTime.UtcNow.ToString("ddMMyyyyHHmmssfff");
        }

    }
}
