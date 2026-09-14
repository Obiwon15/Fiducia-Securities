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

            product.IssueDate = model.IssueDate.Value;
            product.MaturityDate = model.MaturityDate.Value;
            product.FirstSettlementDate = model.FirstSettlementDate.Value;
           
            product.ProductType = model.ProductType;
           
            product.CountBasis = model.CountBasis.Value;

            product.SecAndFmdqCharge = model.SecAndFmdqCharge;  
            product.Commsission = model.Commsission;

            product.FmdqCharge = model.fmdqCharge;
            product.CustodyCharge = model.custodyCharge;

            product.Depository = model.Depository;

            if (model.ProductType == ProductType.InterestBearing)
            {
                product.CouponRate = model.CouponRate;
                product.CouponFrequency = model.CouponFrequency;
                product.LastCouponDate = model.LastCouponDate;
                product.NextCouponDate = model.NextCouponDate;
                product.WithouholdingTax = model.WithouholdingTax;
                product.InterestBearingInstrumentType = model.InterestBearingInstrumentType.Value;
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
            request.Approved_By_Branch_Id = user.Branch;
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
            request.Depository = model.Depository;           
        }

        // SecurityName carries the same system-generated sequence as the SecurityCode (one number per
        // product, assigned at creation), so two products for the same instrument + maturity no longer
        // share a name. SecurityName is a match key (Mark-to-Market matches InstrumentName == SecurityName,
        // and products are grouped by SecurityName), so a unique name removes that ambiguity too.
        public static string GenerateSecurityName(string instrumentName, DateOnly maturityDate, long sequence)
        {
            var newname = $"{instrumentName.ToUpperInvariant()}{maturityDate.Month:D2}{maturityDate.Day:D2}{maturityDate.Year:D4}";
            newname = newname.Replace(" ", "-");
            return $"{newname}-{sequence:D8}";
        }

        // PRD "Product Factory - Securities Product Code Generation": a product code is
        //   {BOND TYPE}-{MMDDYYYY}-{8-digit sequence}   e.g.  FGNBOND-08272027-00000001
        // Bond type is derived from the Instrument Name (alphanumerics only, upper-cased); the maturity
        // date is MMDDYYYY; the 8-digit sequence is a global, system-generated unique number assigned when
        // the product is created (see NextProductCodeSequenceAsync). The sequence guarantees uniqueness, so
        // two products with the same bond type + maturity no longer collide.
        public static string GenerateSecurityCode(string instrumentName, DateOnly maturityDate, long sequence)
        {
            var name = Regex.Replace(instrumentName.Trim(), "[^a-zA-Z0-9]", String.Empty, RegexOptions.Compiled, TimeSpan.FromSeconds(5))
                .ToUpperInvariant();

            if (string.IsNullOrEmpty(name) || name.Length < 2)
                throw new ArgumentException("name must be at least 2 characters long.");

            var datePart = $"{maturityDate.Month:D2}{maturityDate.Day:D2}{maturityDate.Year:D4}";
            return $"{name}-{datePart}-{sequence:D8}";
        }

        // Assign SecurityName and SecurityCode together as ONE unit — they always share the same sequence
        // and must never diverge. Setting them in a single tuple assignment means a future edit/merge can't
        // accidentally keep one and drop the other (which is how products ended up with a valid SecurityCode
        // but a null SecurityName).
        public static (string securityName, string securityCode) GenerateSecurityIdentifiers(
            string instrumentName, DateOnly maturityDate, long sequence)
            => (GenerateSecurityName(instrumentName, maturityDate, sequence),
                GenerateSecurityCode(instrumentName, maturityDate, sequence));

    }


  

}



