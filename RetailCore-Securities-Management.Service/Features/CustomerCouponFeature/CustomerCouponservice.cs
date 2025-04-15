using Azure.Core;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures.Model;
using RetailCore_Securities_Management.Service.Features.CustomerCouponFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.CustomerCouponFeature
{
    public class CustomerCouponservice : ICustomerCouponservice
    {
        private readonly IGenericRepository<CouponSchedule> _repo;
        private readonly IGenericRepository<SecurityBooking> _repoSecurityBooking;
        private readonly IGenericRepository<SecurityTransaction> _repoSecurityTransaction;
        private readonly IGenericRepository<CustomerCouponRequest> _repoCustomerCouponRequest;
        private readonly IGenericRepository<CustomerPortfolio> _repoCustomerPortfolio;
        private readonly IAccountEntry _accountEntry;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<CustomerSecurityBooking> _repoCustomerBooking;
        private readonly IGenericRepository<CustomerCoupon> _customerCouponRepo;


        public CustomerCouponservice(IGenericRepository<CouponSchedule> repo, IGenericRepository<SecurityBooking> repoSecurityBooking, IGenericRepository<SecurityTransaction> repoSecurityTransaction, IGenericRepository<CustomerCouponRequest> repoCustomerCoupon, IGenericRepository<CustomerPortfolio> repoCustomerPortfolio, IGenericRepository<CustomerCouponRequest> repoCustomerCouponRequest, IAccountEntry accountEntry, IGenericRepository<Product> productRepo, IGenericRepository<CustomerSecurityBooking> repoCustomerBooking, IGenericRepository<CustomerCoupon> customerCouponRepo)
        {
            _repo = repo;
            _repoSecurityBooking = repoSecurityBooking;
            _repoSecurityTransaction = repoSecurityTransaction;
            _repoCustomerCouponRequest = repoCustomerCoupon;
            _repoCustomerPortfolio = repoCustomerPortfolio;
            _repoCustomerCouponRequest = repoCustomerCouponRequest;
            _accountEntry = accountEntry;
            _productRepo = productRepo;
            _repoCustomerBooking = repoCustomerBooking;
            _customerCouponRepo = customerCouponRepo;
        }

        public async Task<AppResponse<Guid>> CustomerCouponPaymentRequest(CustomerCouponRequestModel model, AppUser user,string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            var securityBooking = await _repoSecurityBooking.GetBy(c => c.Id == model.SecurityBookdingId);
            if (securityBooking is null)
                throw new ValidationException("Booking record not found");

            CustomerCouponRequest request = new CustomerCouponRequest();
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            //  request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<CustomerCouponRequestModel>(model, options);
            request.RequestStatus = RequestStatus.InReview;
            request.Request = $"{model.SecurityCode} -{securityBooking.Portfolio_Type_Category.ToString()} Coupon";
            request.Department = user.Department;
            request.SecurityBookingId = model.SecurityBookdingId;

            await _repoCustomerCouponRequest.AddAsync(request);

            if (user.Is_Super.ToLower() == "true")
            {
                await ApproveRequest(request.Id, user, token);
                return new AppResponse<Guid>(request.Id, "Request created and approved", null);

            }
            else
            {
                return new AppResponse<Guid>(request.Id, "Request created", null);
            }


        }


        public async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user, string token)
        {
            var record = await _repoCustomerCouponRequest.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {(record.RequestStatus.ToString())}");

            var oldRecordValue = record;

            record.RequestStatus = RequestStatus.Approved;
            record.Approved_By = user.FullName;
            record.Approved_By_Id = user.UserId;
            record.Approved_By_BranchName = user.BranchName;
            record.Created_By_Branch = user.Branch;
            record.ApprovedOn = DateTime.UtcNow;
            record.Updated_At = DateTime.UtcNow;

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<CustomerCouponRequestModel>(record.MetaInfo, options);

            try
            {
                var paylist = await GetPaymentList(new DueCouponFilter() { CouponDate = model.CouponDate, SecurityBookingId = model.SecurityBookdingId }, user);
                await _accountEntry.Customer_CouponPay(record.SecurityBookingId.Value, paylist.Results.ToList(), user, token);
            
            }
            catch (Exception)
            {

                throw;
            }


            return new AppResponse<bool>(true, $" approved", null);
        }

        public async Task<PagedResponse<IReadOnlyList<CustomerSecurityCouponList>>> GetDueCustomerCouponPayment(DueCustomerCouponFilter filter, AppUser user)
        {

            //get security for this coupon date
            var couponDates = await _repo.GetAllQueryable(null, null, c => c.SecurityBooking);
            couponDates = couponDates.OrderBy(c => c.CouponDate);
             
            var records = await _repoSecurityTransaction.GetAllQueryable(c => c.TradeDate <= filter.CouponDate
                                                        && c.BookingType == BookingType.Customer
                                                        && c.CustomerTransactionType == BookingTransactionType.Buy
                                                        , null);


            if (!string.IsNullOrEmpty(filter.Search))
            {

            }

            var groupedresult = (from m in records
                                 join s in couponDates
                                 on m.SecurityBookingId equals s.SecurityBookingId
                                 //  group  m by m.SecurityBookingId into g
                                 select new CustomerSecurityCouponList()
                                 {
                                     Security = m.SecurityName,
                                     CouponDate = s.CouponDate,
                                     Id = m.SecurityBookingId,
                                     Position = s.SecurityBooking.Position,
                                     TotalCouponAmountDue= PaymentCalc(s.SecurityBooking.Position,m.Price,s.CouponDate),
                                     Portfolio_Type_Category = s.SecurityBooking.Portfolio_Type_Category
                                     //   TotalCouponAmountDue= glo
                                 }
                          );

            var groupwithsum = (from r in records
                                group r by r.SecurityBookingId into g

                                select new CustomerSecurityCouponList()
                                {
                                    TotalCouponAmountDue = g.Sum(c => c.FaceValue),
                                    Id = g.Key,

                                });


            var finalreult = (from r in groupedresult
                              join s in groupwithsum
                              on r.Id equals s.Id
                              orderby r.CouponDate
                              select new CustomerSecurityCouponList()
                              {
                                  Id = r.Id,
                                  CouponDate = r.CouponDate,
                                  Position = r.Position,
                                  Security = r.Security,
                                  TotalCouponAmountDue = s.TotalCouponAmountDue,
                                 Portfolio_Type_Category= s.Portfolio_Type_Category
                              });

            var pagedData = finalreult.Paginate(filter.Page, filter.Page_Size);
            //get coupon sechedule dates, check if the coupon date matches passed date

            var count = finalreult.Count();

            var mylist = pagedData.ToList();

            return new PagedResponse<IReadOnlyList<CustomerSecurityCouponList>>("Success", mylist, count, filter.Page, filter.Page_Size);
        }


        public async Task<PagedResponse<IReadOnlyList<CustomerCouponPaymentList>>> GetPaymentList(DueCouponFilter filter, AppUser user)
        {
            //get security for this coupon date
            var couponDates = await _repo.GetAllQueryable(c => c.SecurityBookingId == filter.SecurityBookingId, null, null);
            // couponDates = couponDates.OrderBy(c => c.CouponDate);

            TimeOnly time = new TimeOnly(0, 0, 0);
            DateTime coupondateditme = filter.CouponDate.ToDateTime(time);

            var customerPortfolios = await _repoCustomerPortfolio.GetAllQueryable(null);

            //  var trans = await _repoSecurityBooking.GetAllQueryable(null, null, null);
            //then sum the  bookings for this coupon
            var customerCoupons = await _customerCouponRepo.GetAllQueryable(c=>c.SecurityBookingId== filter.SecurityBookingId
                                                                           && c.CouponDate== filter.CouponDate, null, null);
                                                        //await _repoSecurityTransaction.GetAllQueryable(c => c.SecurityBookingId == filter.SecurityBookingId
                                                       // && c.BookingType == BookingType.Customer
                                                      //  && c.CustomerTransactionType == BookingTransactionType.Buy
                                                     //   && c.TradeDate <=filter.CouponDate
                                                     //   , null);
            if (!string.IsNullOrEmpty(filter.Search))
            {

            }

            var records = (from m in customerCoupons
                           join p in customerPortfolios
                           on m.PortfolioId equals p.Id

                           select new CustomerCouponPaymentList()
                           {
                               CustomerName = p.FirstName,
                               AccountNumber = p.AccountNumber,
                               FaceValue = m.Position,
                               SecurityBookingId = m.SecurityBookingId,
                               //PortfolioId = m.p,
                               Id = m.Id,
                               RedemptionAmount = m.AmountDue

                           });
             
            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<CustomerCouponPaymentList>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }



        public async Task<AppResponse<object>> Stats(string filterBy, AppUser user)
        {
            var records = await _repoCustomerCouponRequest.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = GenericFilters<CustomerCouponRequest>
                 .ApplyOwnerFilter(filterBy, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            anaytics.Add("P", records.Count(c => c.RequestStatus == RequestStatus.InReview));
            anaytics.Add("D", records.Count(c => c.RequestStatus == RequestStatus.Draft));
            anaytics.Add("A", records.Count(c => c.RequestStatus == RequestStatus.Approved));
            anaytics.Add("R", records.Count(c => c.RequestStatus == RequestStatus.InIssue));

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<AppResponse<object>> RequestStats(string filterBy, AppUser user)
        {
            var records = await _repoCustomerCouponRequest.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = GenericFilters<CustomerCouponRequest>
                 .ApplyOwnerFilter(filterBy, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            anaytics.Add("P", records.Count(c => c.RequestStatus == RequestStatus.InReview));
            anaytics.Add("D", records.Count(c => c.RequestStatus == RequestStatus.Draft));
            anaytics.Add("A", records.Count(c => c.RequestStatus == RequestStatus.Approved));
            anaytics.Add("R", records.Count(c => c.RequestStatus == RequestStatus.InIssue));

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<PagedResponse<IReadOnlyList<CustomerCouponRequest>>> GetRequests(CustomerCouponRequestFilter filter, AppUser user)
        {
            var records = await _repoCustomerCouponRequest.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();


            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is null)
                {
                    records = records.Where(
                                c => c.Request.ToLower().Contains(filter.Search.ToLower())
                                ).AsQueryable();
                }
                else
                {
                    switch (filter.FilterParam)
                    {
                        case RequestFilterParam.RequestName:
                            records = records.Where(
                                c => c.Request.ToLower().Contains(filter.Search.ToLower())
                                ).AsQueryable();
                            break;

                        case RequestFilterParam.RequestId:
                            Guid.TryParse(filter.Search, out Guid result);
                            records = records.Where(
                                c => c.Id == result
                                ).AsQueryable();
                            break;

                        case RequestFilterParam.InitiatorName:
                            records = records.Where(
                                c => c.Request.ToLower().Contains(filter.Search.ToLower())
                                ).AsQueryable();
                            break;

                    }

                }
            }
           
            records = GenericFilters<CustomerCouponRequest>
                 .ApplyOwnerFilter(filter.FilterBy, user, records);

            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));
             

            if (filter.Initiator_In is not null)
                records = records.Where(c => filter.Initiator_In.Contains(c.InitiatorId));


            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());


            var count = records.Count();

            var pagedData = records.GetPaginatedReponseAsync(filter.Page, filter.Page_Size);


            return new PagedResponse<IReadOnlyList<CustomerCouponRequest>>("Success", pagedData, count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<CustomerCouponRequestDetailModel>> Details(Guid id)
        {
            var securitybooking = await _repoSecurityBooking.GetByIdAsync(id);
            if (securitybooking is null)
                throw new ValidationException("Securing purchase info not found");

            var product = await _productRepo.GetByIdAsync(securitybooking.ProductId);
            if (product is null)
                throw new ValidationException("Product not found");

            var transactions = await _repoSecurityTransaction.GetAllQueryable(c => c.SecurityBookingId==id
                                                        && c.BookingType == BookingType.Customer
                                                        && c.CustomerTransactionType == BookingTransactionType.Buy
                                                        , null);

            var model = new CustomerCouponRequestDetailModel()
            {
                Id = securitybooking.Id,
                TotalCouponAmountDue = transactions.Sum(c=>c.FaceValue),
              //  RedemptionApprovalStatus = record.CouponApprovalStatus,
              //  CouponDate = 
                Currency = product.Currency,
                Description = "",
                Issuer = securitybooking.Issuer,
                MaturityDate = securitybooking.MaturityDate,
                Position = securitybooking.Position,
                WithHoldingTax = product.WithouholdingTax,
                CouponRate = product.CouponRate,
                SecurityBookingId = securitybooking.Id,
                CouponPaymentFrequency = product.CouponFrequency,
                DayCountBasis = product.CountBasis,
                Security = securitybooking.SecurityCode,



            };

            return new AppResponse<CustomerCouponRequestDetailModel>(model, "Corporate Coupon details returned successfully", null);
        }


        private static decimal PaymentCalc(decimal faceValue, decimal couponRate, DateOnly couponDate)
        {
            //TODO: Coupon can be 1year now for Angola bond, 

            var compInterestInterval = 2; // Coupon Interval is always Semi-Annual
            decimal tenor = 0;
            decimal totalDaysInYear = 0;
            if (DateTime.IsLeapYear(couponDate.Year))
            {
                tenor = 182;
                totalDaysInYear = 366;
            }
            else
            {
                tenor = 181;
                totalDaysInYear = 365;
            }

            var cRate = couponRate / 100;
            var tenorPerYear = tenor / totalDaysInYear;
            var result = faceValue * cRate * tenorPerYear;
            return Math.Round(result, 2);
        }

    }
}
