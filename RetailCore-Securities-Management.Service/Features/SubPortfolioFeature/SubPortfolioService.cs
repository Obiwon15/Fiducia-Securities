using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Exceptions;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature
{
    public class SubPortfolioService : ISubPortfolioService
    {
        private readonly IGenericRepository<SubPortfolio> _repo;
        private readonly IGenericRepository<SecurityBooking> _repoBooking;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly IPortfolioActivityLogService _activityplogService;
        private readonly ISubPortfolioRequestService _requestService;

        public SubPortfolioService(
            IGenericRepository<SubPortfolio> repo,
            IGenericRepository<SecurityBooking> repoBooking,
            IGenericRepository<Product> repoProduct,
            ISecurityActivityLogService activitylogService,
            IPortfolioActivityLogService activityplogService,
            ISubPortfolioRequestService requestService)
        {
            _repo = repo;
            _repoBooking = repoBooking;
            _repoProduct = repoProduct;
            _activitylogService = activitylogService;
            _activityplogService = activityplogService;
            _requestService = requestService;
        }

        public async Task<AppResponse<bool>> DeleteSubPortfolio(Guid id, AppUser user)
        {
            var subPortfolio = await _repo.GetByIdAsync(id);
            if (subPortfolio == null || subPortfolio.Deleted)
            {
                throw new ValidationException("Sub-portfolio not found");
            }

            // Check if sub-portfolio has historical trades
            var hasHistoricalTrades = await HasHistoricalTrades(id);
            if (hasHistoricalTrades)
            {
                throw new ValidationException("Cannot delete sub-portfolio with historical trades. Sub-portfolios with trade history cannot be deleted.");
            }

            subPortfolio.Deleted = true;
            subPortfolio.Deleted_At = DateTime.UtcNow;
            subPortfolio.Deleted_By_Id = user.UserId;

            await _repo.UpdateAsync(subPortfolio);

            await _activityplogService.AddLog(new() 
            { 
                Description = $"Sub-portfolio '{subPortfolio.SubPortfolioName}' ({subPortfolio.SubPortfolioCode}) deleted by {user.FullName}",
                SecurityBookingId = null,
                SecurityBookingRequestId = null,
                SubPortfolioId = subPortfolio.Id
            });

            return new AppResponse<bool>(true, "Sub-portfolio deleted successfully", null);
        }

        public async Task<AppResponse<bool>> ActivateSubPortfolio(Guid id, AppUser user)
        {
            var subPortfolio = await _repo.GetByIdAsync(id);
            if (subPortfolio == null || subPortfolio.Deleted)
            {
                throw new ValidationException("Sub-portfolio not found");
            }

            if (subPortfolio.Status == SubPortfolioStatus.Active)
            {
                return new AppResponse<bool>(true, "Sub-portfolio is already active", null);
            }

            subPortfolio.Status = SubPortfolioStatus.Active;
            subPortfolio.Updated_At = DateTime.UtcNow;

            await _repo.UpdateAsync(subPortfolio);

            await _activityplogService.AddLog(new() 
            { 
                Description = $"Sub-portfolio '{subPortfolio.SubPortfolioName}' ({subPortfolio.SubPortfolioCode}) activated by {user.FullName}",
                SecurityBookingId = null,
                SecurityBookingRequestId = null,
                SubPortfolioId = subPortfolio.Id
            });

            return new AppResponse<bool>(true, "Sub-portfolio activated successfully", null);
        }

        public async Task<AppResponse<Guid>> DeactivateSubPortfolio(Guid id, AppUser user, string token)
        {
            var model = new DeactivateSubPortfolioModel
            {
                SubPortfolioId = id,
                SaveAsDraft = false
            };
            return await _requestService.CreateDeactivationRequest(id, model, user, token);
        }

        public async Task<AppResponse<SubPortfolioDetailsModel>> GetSubPortfolioById(Guid id)
        {
            var subPortfolio = await _repo.GetByIdAsync(id);
            if (subPortfolio == null || subPortfolio.Deleted)
            {
                throw new ValidationException("Sub-portfolio not found");
            }

            var hasHistoricalTrades = await HasHistoricalTrades(id);
            var hasActivePositions = await HasActivePositions(id);
            var liveFaceValue = await LiveFaceValueBySubPortfolio(new[] { id });

            var details = new SubPortfolioDetailsModel
            {
                Id = subPortfolio.Id,
                SubPortfolioName = subPortfolio.SubPortfolioName,
                SubPortfolioCode = subPortfolio.SubPortfolioCode,
                PortfolioCategory = subPortfolio.PortfolioCategory,
                SubPortfolioCurrency = subPortfolio.SubPortfolioCurrency,
                Status = subPortfolio.Status,
                Description = subPortfolio.Description,
                Created_At = subPortfolio.Created_At,
                //FaceValue = subPortfolio.TotalFaceValue,
                FaceValue = liveFaceValue.GetValueOrDefault(subPortfolio.Id),
                ProfitOrLossOnMTM = subPortfolio.TotalUnrealisedGainLoss,
                Updated_At = subPortfolio.Updated_At,
                Created_By = subPortfolio.Created_By,
                HasHistoricalTrades = hasHistoricalTrades,
                HasActivePositions = hasActivePositions
            };

            return new AppResponse<SubPortfolioDetailsModel>(details, "Sub-portfolio retrieved successfully", null);
        }

        public async Task<AppResponse<SubPortfolioListResponse>> GetSubPortfolios(SubPortfolioFilterModel filter, AppUser user = null)
        {
            var query = await _repo.GetAllQueryable(x => !x.Deleted);
            query = query.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam == null)
                {
                    query = query.Where(
                        c => c.SubPortfolioName.ToLower().Contains(filter.Search.ToLower()) ||
                        c.SubPortfolioCode.ToLower().Contains(filter.Search.ToLower()) ||
                        (c.Description != null && c.Description.ToLower().Contains(filter.Search.ToLower()))
                    ).AsQueryable();
                }
                else
                {
                    switch (filter.FilterParam)
                    {
                        case SubPortfolioFilterParam.SubPortfolioName:
                            query = query.Where(
                                c => c.SubPortfolioName.ToLower().Contains(filter.Search.ToLower())
                            ).AsQueryable();
                            break;

                        case SubPortfolioFilterParam.SubPortfolioCode:
                            query = query.Where(
                                c => c.SubPortfolioCode.ToLower().Contains(filter.Search.ToLower())
                            ).AsQueryable();
                            break;

                        case SubPortfolioFilterParam.Description:
                            query = query.Where(
                                c => c.Description != null && c.Description.ToLower().Contains(filter.Search.ToLower())
                            ).AsQueryable();
                            break;
                    }
                }
            }

            if (user != null && !string.IsNullOrEmpty(filter.Filter_by))
            {
                query = GenericFilters<SubPortfolio>
                    .ApplyOwnerFilter(filter.Filter_by, user, query);
            }

            if (filter.PortfolioCategory.HasValue)
            {
                var classificationFilter = filter.PortfolioCategory.Value;
                query = query.Where(x => x.PortfolioCategory == classificationFilter);
            }

            if (!string.IsNullOrWhiteSpace(filter.SubPortfolioCurrency))
            {
                var currencyFilter = filter.SubPortfolioCurrency.Trim().ToUpper();
                query = query.Where(x => x.SubPortfolioCurrency.ToUpper() == currencyFilter);
            }

            // Apply SubPortfolioCode filter
            if (!string.IsNullOrWhiteSpace(filter.SubPortfolioCode))
            {
                var codeFilter = filter.SubPortfolioCode.Trim();
                query = query.Where(x => x.SubPortfolioCode.Contains(codeFilter));
            }

            // Apply SubPortfolioName filter
            if (!string.IsNullOrWhiteSpace(filter.SubPortfolioName))
            {
                var nameFilter = filter.SubPortfolioName.Trim();
                query = query.Where(x => x.SubPortfolioName.Contains(nameFilter));
            }

            // Apply Date range filters
            if (filter.Start_Date != null)
                query = query.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date != null)
                query = query.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            // Summary must be computed before Status/Status_In narrow the query below — otherwise
            // filtering the list to one status would collapse the other bucket's count to zero.
            var summary = new Dictionary<string, int>
            {
                { "Active", query.Count(x => x.Status == SubPortfolioStatus.Active) },
                { "Inactive", query.Count(x => x.Status == SubPortfolioStatus.Inactive) }
            };

            if (filter.Status.HasValue)
            {
                var statusFilter = filter.Status.Value;
                query = query.Where(x => x.Status == statusFilter);
            }

            if (filter.Status_In != null && filter.Status_In.Any())
            {
                query = query.Where(x => filter.Status_In.Contains(x.Status));
            }

            var totalCount = query.Count();

            var pageNumber = filter.Page > 0 ? filter.Page : 1;
            var pageSize = filter.Page_Size > 0 ? filter.Page_Size : 10;
            var skip = (pageNumber - 1) * pageSize;

            var subPortfolios = query
                .OrderByDescending(x => x.Updated_At)
                .ThenBy(x => x.SubPortfolioCode)
                .Skip(skip)
                .Take(pageSize)
                .ToList();

            var liveFaceValue = await LiveFaceValueBySubPortfolio(subPortfolios.Select(sp => sp.Id).ToList());

            var details = subPortfolios.Select(sp => new SubPortfolioDetailsModel
            {
                Id = sp.Id,
                SubPortfolioName = sp.SubPortfolioName,
                SubPortfolioCode = sp.SubPortfolioCode,
                PortfolioCategory = sp.PortfolioCategory,
                SubPortfolioCurrency = sp.SubPortfolioCurrency,
                Status = sp.Status,
                Description = sp.Description,
                //FaceValue = sp.TotalFaceValue,
                FaceValue = liveFaceValue.GetValueOrDefault(sp.Id),
                ProfitOrLossOnMTM = sp.TotalUnrealisedGainLoss,
                Created_At = sp.Created_At,
                Updated_At = sp.Updated_At,
                Created_By = sp.Created_By,
                HasHistoricalTrades = false, 
                HasActivePositions = false 
            }).ToList();

            var pagedResponse = new PagedResponse<List<SubPortfolioDetailsModel>>(
                "",
                details,
                totalCount,
                pageNumber,
                pageSize);

            var response = new SubPortfolioListResponse
            {
                Data = pagedResponse,
                Summary = summary
            };

            return new AppResponse<SubPortfolioListResponse>(
                response,
                "Sub-portfolios retrieved successfully",
                null);
        }

        public async Task<AppResponse<bool>> VerifyCodeUnique(string code, Guid? excludeId = null)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return new AppResponse<bool>(false, "Code is required", "Code cannot be empty");
            }

            var codeFilter = code.Trim().ToLower();
            var query = await _repo.GetAllQueryable(x => 
                x.SubPortfolioCode.Trim().ToLower() == codeFilter && !x.Deleted);

            if (excludeId.HasValue)
            {
                query = query.Where(x => x.Id != excludeId.Value);
            }

            var exists = query.Any();

            return new AppResponse<bool>(!exists, exists ? "Code already exists" : "Code is available", null);
        }

        public async Task<AppResponse<List<SubPortfolioDetailsModel>>> GetSubPortfoliosByClassification(Portfolio_Type_Category classification)
        {
            //var subPortfolios = await _repo.GetAllQueryable(x =>
            //    x.PortfolioCategory == classification &&
            //    !x.Deleted &&
            //    x.Status == SubPortfolioStatus.Active);
            var subPortfolios = (await _repo.GetAllQueryable(x =>
                x.PortfolioCategory == classification &&
                !x.Deleted &&
                x.Status == SubPortfolioStatus.Active)).ToList();

            var liveFaceValue = await LiveFaceValueBySubPortfolio(subPortfolios.Select(sp => sp.Id).ToList());

            var details = subPortfolios.Select(sp => new SubPortfolioDetailsModel
            {
                Id = sp.Id,
                SubPortfolioName = sp.SubPortfolioName,
                SubPortfolioCode = sp.SubPortfolioCode,
                PortfolioCategory = sp.PortfolioCategory,
                SubPortfolioCurrency = sp.SubPortfolioCurrency,
                Status = sp.Status,
                Description = sp.Description,
                Created_At = sp.Created_At,
                //FaceValue = sp.TotalFaceValue,
                FaceValue = liveFaceValue.GetValueOrDefault(sp.Id),
                ProfitOrLossOnMTM = sp.TotalUnrealisedGainLoss,
                Updated_At = sp.Updated_At,
                Created_By = sp.Created_By,
                HasHistoricalTrades = false,
                HasActivePositions = false
            }).ToList();

            return new AppResponse<List<SubPortfolioDetailsModel>>(details, "Sub-portfolios retrieved successfully", null);
        }

        /// <summary>
        /// Face value per sub-portfolio, computed live from its bookings instead of the stored
        /// SubPortfolio.TotalFaceValue (which only EOD jobs write), so a trade shows immediately.
        /// Same rule as the sub-portfolio drill-down (SecurityBookingService.GetSubPortfolioDetail):
        /// only position bookings count (not ThirdParty / SoloTrade / Settlement rows, not closed
        /// Sells, not fully-flat positions), each at settled + pending face (TotalFaceOf).
        /// One query for all requested sub-portfolios.
        /// </summary>
        private async Task<Dictionary<Guid, decimal>> LiveFaceValueBySubPortfolio(ICollection<Guid> subPortfolioIds)
        {
            if (subPortfolioIds.Count == 0) return new Dictionary<Guid, decimal>();

            var bookings = (await _repoBooking.GetAllQueryable(b =>
                    b.SubPortfolioId.HasValue && subPortfolioIds.Contains(b.SubPortfolioId.Value)))
                .ToList();

            return bookings
                .Where(IsSubPortfolioHolding)
                .GroupBy(b => b.SubPortfolioId!.Value)
                .ToDictionary(g => g.Key, g => Math.Round(g.Sum(SecurityBookingService.TotalFaceOf), 12));
        }

        // Mirrors the holdings filter in SecurityBookingService.GetSubPortfolioDetail.
        private static bool IsSubPortfolioHolding(SecurityBooking b) =>
            b.BookingTransactionType != BookingTransactionType.ThirdParty
            && b.BookingTransactionType != BookingTransactionType.SoloTrade
            && b.BookingTransactionType != BookingTransactionType.Settlement
            && (b.BookingTransactionType != BookingTransactionType.Sell || b.FaceValue != 0m)
            && (b.FaceValue != 0m || b.BookValue != 0m || b.Consideration != 0m
                || b.MaturityProcessingStatus == MaturityProcessingStatus.Completed);

        private async Task<bool> HasHistoricalTrades(Guid subPortfolioId)
        {
            // Check if there are any bookings (trades) associated with this sub-portfolio
            var query = await _repoBooking.GetAllQueryable(x => 
                x.SubPortfolioId == subPortfolioId && 
                !x.Deleted);

            return query.Any();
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

        public async Task<AppResponse<List<SubPortfolioIBIInstrumentModel>>> GetInterestBearingInstruments(Guid subPortfolioId)
        {
            var subPortfolio = await _repo.GetByIdAsync(subPortfolioId);
            if (subPortfolio == null || subPortfolio.Deleted)
                throw new ValidationException("Sub-portfolio not found");

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            
            // Get all Interest Bearing bookings for this sub-portfolio
            var bookings = await _repoBooking.GetAllQueryable(x => 
                x.SubPortfolioId == subPortfolioId && 
                x.ProductType == ProductType.InterestBearing &&
                (x.BookingTransactionType == BookingTransactionType.Buy || 
                 x.BookingTransactionType == BookingTransactionType.Sell) &&
                !x.Deleted);

            var productIds = bookings.Select(x => x.ProductId).Distinct().ToList();
            var products = (await _repoProduct.GetAsync(p =>
                productIds.Contains(p.Id) &&
                p.ProductType == ProductType.InterestBearing &&
                (p.State == ProductState.Active || p.State == ProductState.Inactive || p.State == ProductState.Matured)))
                .ToDictionary(p => p.Id, p => p);

            // Group by ProductId and aggregate
            var groupedBookings = bookings
                .AsEnumerable()
                .Where(b => products.ContainsKey(b.ProductId))
                .GroupBy(b => b.ProductId)
                .Select(g =>
                {
                    var product = products[g.Key];
                    var bookingsList = g.ToList();
                    
                    var settledBookings = bookingsList.Where(b => b.ValueDate <= today);
                    var unsettledBookings = bookingsList.Where(b => b.ValueDate > today);
                    
                    var totalFaceValue = bookingsList.Sum(b => b.FaceValue);
                    var settledBookValue = settledBookings.Sum(b => b.Consideration);
                    var unsettledBookValue = unsettledBookings.Sum(b => b.Consideration);
                    var totalBookValue = bookingsList.Sum(b => b.Consideration);
                    
                    // Calculate weighted average price and dirty price
                    decimal weightedAveragePrice = 0;
                    decimal weightedAverageDirtyPrice = 0;
                    
                    if (totalFaceValue > 0)
                    {
                        var totalPriceWeighted = bookingsList.Sum(b => b.Price * b.FaceValue);
                        var totalDirtyPriceWeighted = bookingsList.Sum(b => b.DirtyPrice * b.FaceValue);
                        weightedAveragePrice = totalPriceWeighted / totalFaceValue;
                        weightedAverageDirtyPrice = totalDirtyPriceWeighted / totalFaceValue;
                    }

                    return new SubPortfolioIBIInstrumentModel
                    {
                        InstrumentName = product.SecurityName,
                        InstrumentId = product.Id,
                        FaceValue = totalFaceValue,
                        SettledBookValue = settledBookValue,
                        UnsettledBookValue = unsettledBookValue,
                        TotalBookValue = totalBookValue,
                        WeightedAveragePrice = Math.Round(weightedAveragePrice, 12), // was 2
                        WeightedAverageDirtyPrice = Math.Round(weightedAverageDirtyPrice, 12) // was 2
                    };
                })
                .ToList();

            return new AppResponse<List<SubPortfolioIBIInstrumentModel>>(groupedBookings, "Interest Bearing Instruments retrieved successfully", null);
        }

        public async Task<AppResponse<List<SubPortfolioDIInstrumentModel>>> GetDiscountInstruments(Guid subPortfolioId)
        {
            var subPortfolio = await _repo.GetByIdAsync(subPortfolioId);
            if (subPortfolio == null || subPortfolio.Deleted)
                throw new ValidationException("Sub-portfolio not found");

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            
            // Get all Discount Instrument bookings for this sub-portfolio
            var bookings = await _repoBooking.GetAllQueryable(x => 
                x.SubPortfolioId == subPortfolioId && 
                x.ProductType == ProductType.NonInterestBearing &&
                (x.BookingTransactionType == BookingTransactionType.Buy || 
                 x.BookingTransactionType == BookingTransactionType.Sell) &&
                !x.Deleted);

            var productIds = bookings.Select(x => x.ProductId).Distinct().ToList();
            // Include Inactive/Matured products too, not just Active — see GetInterestBearingInstruments.
            var products = (await _repoProduct.GetAsync(p =>
                productIds.Contains(p.Id) &&
                p.ProductType == ProductType.NonInterestBearing &&
                (p.State == ProductState.Active || p.State == ProductState.Inactive || p.State == ProductState.Matured)))
                .ToDictionary(p => p.Id, p => p);

            // Group by ProductId and aggregate
            var groupedBookings = bookings
                .AsEnumerable()
                .Where(b => products.ContainsKey(b.ProductId))
                .GroupBy(b => b.ProductId)
                .Select(g =>
                {
                    var product = products[g.Key];
                    var bookingsList = g.ToList();
                    
                    var settledBookings = bookingsList.Where(b => b.ValueDate <= today);
                    var unsettledBookings = bookingsList.Where(b => b.ValueDate > today);
                    
                    var totalFaceValue = bookingsList.Sum(b => b.FaceValue);
                    var settledBookValue = settledBookings.Sum(b => b.Consideration);
                    var unsettledBookValue = unsettledBookings.Sum(b => b.Consideration);
                    var totalBookValue = bookingsList.Sum(b => b.Consideration);
                    
                    // Calculate weighted average price and dirty price
                    decimal weightedAveragePrice = 0;
                    decimal weightedAverageDirtyPrice = 0;
                    decimal weightedAverageYield = 0;
                    
                    if (totalFaceValue > 0)
                    {
                        var totalPriceWeighted = bookingsList.Sum(b => b.Price * b.FaceValue);
                        var totalDirtyPriceWeighted = bookingsList.Sum(b => b.DirtyPrice * b.FaceValue);
                        var totalYieldWeighted = bookingsList.Sum(b => b.Yield * b.FaceValue);
                        weightedAveragePrice = totalPriceWeighted / totalFaceValue;
                        weightedAverageDirtyPrice = totalDirtyPriceWeighted / totalFaceValue;
                        weightedAverageYield = totalYieldWeighted / totalFaceValue;
                    }

                    return new SubPortfolioDIInstrumentModel
                    {
                        InstrumentName = product.SecurityName,
                        InstrumentId = product.Id,
                        FaceValue = totalFaceValue,
                        SettledBookValue = settledBookValue,
                        UnsettledBookValue = unsettledBookValue,
                        TotalBookValue = totalBookValue,
                        WeightedAveragePrice = Math.Round(weightedAveragePrice, 12), // was 2
                        WeightedAverageDirtyPrice = Math.Round(weightedAverageDirtyPrice, 12), // was 2
                        Yield = Math.Round(weightedAverageYield, 12) // was 2
                    };
                })
                .ToList();

            return new AppResponse<List<SubPortfolioDIInstrumentModel>>(groupedBookings, "Discount Instruments retrieved successfully", null);
        }
    }
}

