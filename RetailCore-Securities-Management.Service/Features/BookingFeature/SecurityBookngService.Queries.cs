using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingService
    {
        public async Task<PagedResponse<IReadOnlyList<SecurityBooking>>> GetAll(GetSecurityBookingFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

         if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is not null && filter.FilterParam == 0)
                {
                    records = records.Where(c => c.SecurityCode.ToLower() == filter.Search.ToLower());
                }
                else if (filter.FilterParam is not null && filter.FilterParam == 1)
                {
                    records = records.Where(c => c.SecurityName.ToLower().Contains(filter.Search.ToLower()));
                }
                else
                {
                    records = records.Where(c => c.SecurityCode.ToLower() == filter.Search.ToLower() || c.SecurityName.ToLower().Contains(filter.Search.ToLower()));
                }
            }

            records = GenericFilters<SecurityBooking>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);

            //if (filter.Status_In is not null)
            //    records = records.Where(c => filter.Status_In.Contains(c.State));
            

            //if (filter.Category is not null)
            //    records = records.Where(c => filter.Category == filter.Category.Value);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            if (filter.ProductType is not null)
                records = records.Where(c => c.ProductType == filter.ProductType.Value);

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<SecurityBooking>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<object>> GetStats(string filterBy, Portfolio_Type_Category? category, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (category is not null)
                records = records.Where(c => c.Portfolio_Type_Category == category);

         //   records = records.Where(c => c.State == ProductState.Active || c.State == ProductState.Inactive);

            records = GenericFilters<SecurityBooking>
                   .ApplyOwnerFilter(filterBy, user, records);

            var analytics = new Dictionary<string, int>
            {
                { "All", records.Count() }
            };

            return new AppResponse<object>(analytics, "Stats");
        }

        public async Task<AppResponse<SecurityBookingDetailsModel>> GetDetails(Guid id)
        {
            var record = await _repo.GetBy(c => c.Id == id || c.SecurityBookingRequestId == id);
            if (record is null)
                throw new ValidationException("Record not found");

            SecurityBookingDetailsModel model = new()
            {
                Id = record.Id,
                SecurityBookingRequestId = record.SecurityBookingRequestId,
                ProductId = record.ProductId,
                BookingType = record.BookingType,
                Portfolio_Type_Category = record.Portfolio_Type_Category,
                Portfolio_Type_Sub_Category = record.Portfolio_Type_Sub_Category,
                TradeDate = record.TradeDate,
                ValueDate = record.ValueDate,
                Depository = record.Depository,
                FaceValue = record.FaceValue,
                Price = record.Price,
                Narration = record.Narration,
                Consideration = record.Consideration,
                CustomerPortfolioId = record.CustomerPortfolioId,
                SubAccountId = record.SubAccountId,
                CounterPartyId = record.CounterPartyId,
                CounterPartyName = record.CounterPartyName,

                DiscountRate = record.DiscountRate,
                DiscountValue = record.DiscountValue,
                
              
            };

            record.RecentlyUpdated = false;
            record.RecentlyUpdatedMeta = null;
            await _repo.UpdateAsync(record);

            return new AppResponse<SecurityBookingDetailsModel>(model, "Security booking details", null);
        }

        public async Task<PagedResponse<IReadOnlyList<SecurityTransaction>>> GetTransactions(SecurityTransactionFilter filter, AppUser user)
        {
            var records = await _repoSecurityTransaction.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (!string.IsNullOrEmpty(filter.Search))
            {
              // records = records.Where(c=>c.Id== filter.Search);    
            }

            if(filter.PortfolioId  is not null)
            {
                records = records.Where(c => c.CustomerPortfolioId == filter.PortfolioId.ToString());
            }

            if(filter.CustomerId is not null)
            {
                records = records.Where(c => c.SubAccountId == filter.CustomerId);
            }



            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<SecurityTransaction>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<PagedResponse<IReadOnlyList<SecurityBooking>>> MaturedCustomerInvestment(GetSecurityMaturityBookingFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is not null && filter.FilterParam == 0)
                {
                    records = records.Where(c => c.SecurityCode.ToLower() == filter.Search.ToLower());
                }
                else if (filter.FilterParam is not null && filter.FilterParam == 1)
                {
                    records = records.Where(c => c.SecurityName.ToLower().Contains(filter.Search.ToLower()));
                }
                else
                {
                    records = records.Where(c => c.SecurityCode.ToLower() == filter.Search.ToLower() || c.SecurityName.ToLower().Contains(filter.Search.ToLower()));
                }
            }

            records = GenericFilters<SecurityBooking>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);

           

            if (filter.Start_Date is not null)
                records = records.Where(c => c.MaturityDate >= filter.Start_Date.Value);

            if (filter.End_Date is not null)
                records = records.Where(c => c.MaturityDate <= filter.End_Date.Value);

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<SecurityBooking>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<int>> MaturedCustomerInvestmentCount(string filterBy, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
           // records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

           

            records = GenericFilters<SecurityBooking>
                     .ApplyOwnerFilter(filterBy, user, records);
             
            records = records.Where(c => c.MaturityDate.Year == DateTime.Now.Year
                                          && c.MaturityDate.Month == DateTime.Now.Month
                                          && c.MaturityDate.Day == DateTime.Now.Day);

            var count = records.Count();

          
            return new AppResponse<int>(count,"");
        }

        public async Task<AppResponse<object>> GetSecurityBookingStats(AppUser user)
        {
           

            var securityrecords = await _repo.GetAllQueryable(null, null, null);

            if (securityrecords == null)
            {
                return new AppResponse<object>(null, "Error: Records are null");
            }

            securityrecords = securityrecords.OrderByDescending(c => c.Updated_At).AsQueryable();

            var totalSecurityValue = securityrecords.Sum(c => c.Position);

            var totalFVPL = securityrecords.Where(c => c.Portfolio_Type_Category == Portfolio_Type_Category.FVPL).Sum(c => c.Position);

            var totalFVOCI = securityrecords.Where(c => c.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI).Sum(c => c.Position);

            var totalAVP = securityrecords.Where(c => c.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost).Sum(c => c.Position);


            var analytics = new Dictionary<string, object>();
            analytics.Add("All Securities", new { TotalValue = totalSecurityValue });
            analytics.Add("Fair Value Through Profit or Loss Portfolio", new { TotalValue = totalFVPL });
            analytics.Add("Fair Value Through Other Comprehensive Income Portfolio", new { TotalValue = totalFVOCI });
            return new AppResponse<object>(analytics, "SecurityBookingStats");
        }

        public async Task<AppResponse<object>> GetSecurityInstrumentStats(SecurityStatsFilter filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            var totalSecurityValue = records.Sum(c => c.Position);

            var totalInterestBearing = records.Where(c => c.ProductType == Domain.Entities.ProductType.InterestBearing).Sum(c => c.Position);

            var totalNonInterestBearing = records.Where(c => c.ProductType == Domain.Entities.ProductType.NonInterestBearing).Sum(c => c.Position);

            var analytics = new Dictionary<string, object>();

            analytics.Add("Discount Instrument", new { TotalValue = totalNonInterestBearing });

            analytics.Add("Interest Bearing Instrument", new { TotalValue = totalInterestBearing });

            return new AppResponse<object>(analytics, "SecurityInstrumentStats");
        }

        public async Task<AppResponse<object>> GetTradingActivityStats(SecurityStatsFilter filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            var totalBuy = records.Where(c => c.BookingTransactionType == BookingTransactionType.Buy).Sum(c => c.Position);

            var totalSell = records.Where(c => c.BookingTransactionType == BookingTransactionType.Sell).Sum(c => c.Position);

            var analytics = new Dictionary<string, object>();

            analytics.Add("Security Purchase", new { TotalValue = totalBuy });

            analytics.Add("Security Sale", new { TotalValue = totalSell });

            return new AppResponse<object>(analytics, "TradeActivityStats");
        }

    }

}
