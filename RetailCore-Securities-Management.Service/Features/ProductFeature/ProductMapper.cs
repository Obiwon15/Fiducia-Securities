using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetailCore_Securities_Management.Service.Features.ProductFeature
{
    public static class ProductMapper
    {
        public static Product MapToProduct(NewProductModel model, Product product, bool isNew, AppUser user, string securityName = null, string securityCode = null)
        {
            product.ProductName = model.ProductName;
            product.Issuer = model.Issuer;
            product.Description = model.Description;
            product.InstrumentName = model.InstrumentName;
            product.ISIN = model.ISIN;
            product.BloombergRefNo = model.BloombergRefNo;
            product.Currency = model.Currency;

            product.IssueDate = model.IssueDate.Value.ToUniversalTime();
            product.MaturityDate = model.MaturityDate.Value.ToUniversalTime();
            product.FirstSettlementDate = model.FirstSettlementDate.Value.ToUniversalTime();
            product.ProductType = model.ProductType;
           
            product.CountBasis = model.CountBasis;

            if (model.ProductType == ProductType.InterestBearing)
            {
                product.CouponRate = model.CouponRate;
                product.CouponFrequency = model.CouponFrequency;
                product.FirstCouponDate = model.FirstCouponDate?.ToUniversalTime();
                product.NextCouponDate = model.NextCouponDate?.ToUniversalTime();
                product.WithouholdingTax = model.WithouholdingTax;
            }

            if (isNew)
            {
                product.Created_By = user.FullName;
                product.Created_By_Id = user.UserId;
                product.Created_By_Branch = user.Branch;
                product.Created_By_BranchName = user.BranchName;
                product.SecurityName = securityName;
                product.SecurityCode = securityCode ;
                product.State = ProductState.Pending;

                product.Department = user.Department;
               
            }


            return product;
        }


        public static void RequestApprovalMapping(AppUser user, ProductRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Created_By_Branch = user.Branch;
            request.ApprovedOn = DateTime.UtcNow;
           

            //TODO: Change comment based on request type or pass it as parameter
            request.LastComment = "Creation of product Approved";
        }

        public static void RequestMapping(NewProductModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, ProductRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<NewProductModel>(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.ProductType = model.ProductType;
            request.Request = $"{actiontype} of {model.ProductName}";
            request.Department = user.Department;
           
        }

        public static string GenerateSecurityName(string instrumentName, DateTime maturityDate)
        {
            var newname = $"{instrumentName.ToUpperInvariant()}{maturityDate.Month.ToString("D2")}{maturityDate.Day.ToString("D2")}{maturityDate.Year}";
            return newname;
        }

        //private async Task<Product> ModelMapping(NewProductModel model, Product product, bool isNew, AppUser user)
        //{
        //    return await ProductMapper.MapToProduct(model, product, isNew, user);
        //}
    }


}



