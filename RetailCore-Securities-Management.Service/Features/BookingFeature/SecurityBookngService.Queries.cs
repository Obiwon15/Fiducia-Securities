using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingService
    {
        private IQueryable<SecurityBooking> ApplyListFilters(GetSecurityBookingFilters filter, AppUser user, IQueryable<SecurityBooking> records)
        {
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

            if (filter.Sub_Category_In is not null && filter.Sub_Category_In.Length > 0)
                records = records.Where(c => filter.Sub_Category_In.Contains(c.Portfolio_Type_Sub_Category));

            if (filter.Portfolio_Category_In is not null && filter.Portfolio_Category_In.Length > 0)
                records = records.Where(c => filter.Portfolio_Category_In.Contains(c.Portfolio_Type_Category));

            if (filter.Category is not null)
                records = records.Where(c => c.Portfolio_Type_Category == filter.Category.Value);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            if (filter.ProductType is not null)
                records = records.Where(c => c.ProductType == filter.ProductType.Value);

            return records;
        }

        public async Task<PagedResponse<IReadOnlyList<SecurityBooking>>> GetAll(GetSecurityBookingFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size).ToList();

            // Fetch products to get InstrumentName
            var productIds = pagedResult.Select(r => r.ProductId).Distinct().ToList();
            var products = (await _repoProduct.GetAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id, p => p);

            // Populate InstrumentName for each booking
            foreach (var booking in pagedResult)
            {
                if (products.ContainsKey(booking.ProductId))
                {
                    booking.InstrumentName = products[booking.ProductId].InstrumentName;
                }
            }

            var subPortfolioIds = pagedResult
                .Where(b => b.SubPortfolioId.HasValue)
                .Select(b => b.SubPortfolioId.Value)
                .Distinct()
                .ToList();

            var subPortfolios = new Dictionary<Guid, string>();
            if (subPortfolioIds.Count > 0)
            {
                var subPortfolioList = await _repoSubPortfolio.GetAsync(sp => subPortfolioIds.Contains(sp.Id));
                subPortfolios = subPortfolioList.ToDictionary(sp => sp.Id, sp => sp.SubPortfolioName);
            }

            foreach (var booking in pagedResult)
            {
                if (booking.SubPortfolioId.HasValue &&
                    subPortfolios.TryGetValue(booking.SubPortfolioId.Value, out var subPortfolioName))
                {
                    booking.SubPortfolioName = subPortfolioName;
                }
            }

            var instrumentNames = pagedResult
                .SelectMany(b => new[] { b.SecurityName, b.InstrumentName })
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();

            if (instrumentNames.Count > 0)
            {
                var mtmRecords = await _repoMtmInstrument.GetAsync(m => instrumentNames.Contains(m.InstrumentName));
                var latestMtmByInstrumentName = mtmRecords
                    .GroupBy(m => m.InstrumentName)
                    .ToDictionary(g => g.Key, g => g.Max(x => x.Updated_At));

                foreach (var booking in pagedResult)
                {
                    if (!string.IsNullOrWhiteSpace(booking.SecurityName) &&
                        latestMtmByInstrumentName.TryGetValue(booking.SecurityName, out var securityNameMtmDate))
                    {
                        booking.LastMtmDate = securityNameMtmDate;
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(booking.InstrumentName) &&
                        latestMtmByInstrumentName.TryGetValue(booking.InstrumentName, out var instrumentNameMtmDate))
                    {
                        booking.LastMtmDate = instrumentNameMtmDate;
                    }
                }
            }

            return new PagedResponse<IReadOnlyList<SecurityBooking>>("Success", pagedResult, count, filter.Page, filter.Page_Size);
        }

        public static class CsvExporter
        {
            public static string ToCsv(IEnumerable<IBISecurity> items)
            {
                var csv = new StringBuilder();
                csv.AppendLine("InstrumentName,MaturityDate,BookValue,FaceValue,DirtyPrice,CouponRate,WeightedAveragePrice,Status,LastDate");

                foreach (var item in items)
                {
                    csv.AppendLine(
                        $"{item.InstrumentName}," +
                        $"{item.MaturityDate:yyyy-MM-dd}," +
                        $"{item.BookValue}," +
                        $"{item.FaceValue}," +
                        $"{item.DirtyPrice}," +
                        $"{item.CouponRate}," +
                        $"{item.WeightedAveragePrice}," +
                        $"{item.Status}," +
                        $"{item.LastDate:yyyy-MM-dd}"
                    );
                }

                return csv.ToString();
            }
        }
       

        // ============================================================================
        // CORRECTED GetAllIBISecurities Method
        // ============================================================================
        // Issues Fixed:
        // 1. BookValue was using Consideration instead of actual BookValue
        // 2. WeightedAveragePrice was calculated from sample instead of grouped totals
        // 3. settledBookValue/unsettledBookValue need proper BookValue population
        // ============================================================================

        public async Task<PagedResponse<IReadOnlyList<IBISecurity>>> GetAllIBISecurities(GetSecurityBookingFilters filter, AppUser user)
        {
            // Step 1: Build base query with filters applied at database level
            var bookingsQuery = await _repo.GetAllQueryable(null, null, null);

            // Step 2: Filter for InterestBearing products with Buy/Sell transactions only
            bookingsQuery = bookingsQuery.Where(b =>
                b.BookingTransactionType == BookingTransactionType.Buy ||
                b.BookingTransactionType == BookingTransactionType.Sell);

            // Step 3: Apply Ownership Filter
            bookingsQuery = GenericFilters<SecurityBooking>.ApplyOwnerFilter(filter.Filter_by, user, bookingsQuery);

            // Step 4: Apply Date Range Filters
            if (filter.Start_Date is not null)
                bookingsQuery = bookingsQuery.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                bookingsQuery = bookingsQuery.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            // Step 5: Apply ProductType Filter
            if (filter.ProductType is not null)
                bookingsQuery = bookingsQuery.Where(c => c.ProductType == filter.ProductType.Value);

            // Step 6: Apply Portfolio Category Filter
            if (filter.Portfolio_Category_In is not null && filter.Portfolio_Category_In.Length > 0)
            {
                bookingsQuery = bookingsQuery.Where(c =>
                    filter.Portfolio_Category_In.Contains(c.Portfolio_Type_Category));
            }

            if (filter.Sub_Category_In is not null && filter.Sub_Category_In.Length > 0)
            {
                bookingsQuery = bookingsQuery.Where(c =>
                    filter.Sub_Category_In.Contains(c.Portfolio_Type_Sub_Category));
            }

            // Step 7: Apply Search Filters
            if (!string.IsNullOrEmpty(filter.Search))
            {
                var search = filter.Search.ToLower();
                var isExactMatch = filter.FilterParam == 0;

                if (filter.FilterParam == 0) // Exact match on SecurityCode
                {
                    bookingsQuery = bookingsQuery.Where(c => c.SecurityCode.ToLower() == search);
                }
                else if (filter.FilterParam == 1) // Contains on SecurityName
                {
                    bookingsQuery = bookingsQuery.Where(c => c.SecurityName.ToLower().Contains(search));
                }
                else // Both SecurityCode and SecurityName
                {
                    bookingsQuery = bookingsQuery.Where(c =>
                        c.SecurityCode.ToLower() == search ||
                        c.SecurityName.ToLower().Contains(search));
                }
            }

            // Step 8: Get distinct ProductIds for efficient product lookup
            var productIds = await bookingsQuery
                .Select(x => x.ProductId)
                .Distinct()
                .ToListAsync();

            if (!productIds.Any())
            {
                return new PagedResponse<IReadOnlyList<IBISecurity>>(
                    "Success",
                    new List<IBISecurity>(),
                    0,
                    filter.Page,
                    filter.Page_Size,
                    null,
                    null
                );
            }

            // Step 9: Fetch products in a single query with status filter
            List<Product> productsList;

            if (filter.Status_In is not null && filter.Status_In.Any())
            {
                productsList = await _repoProduct.GetAsync(p =>
                    productIds.Contains(p.Id) &&
                    p.ProductType == ProductType.InterestBearing &&
                    filter.Status_In.Contains(p.State));
            }
            else
            {
                productsList = await _repoProduct.GetAsync(p =>
                    productIds.Contains(p.Id) &&
                    p.ProductType == ProductType.InterestBearing);
            }

            var products = productsList.ToDictionary(p => p.Id, p => p);

            // Step 10: Apply product name/instrument name search if needed
            if (!string.IsNullOrEmpty(filter.Search))
            {
                var search = filter.Search.ToLower();
                var isExactMatch = filter.FilterParam == 0;

                var matchingProductIds = products.Values
                    .Where(p =>
                        (!string.IsNullOrEmpty(p.InstrumentName) &&
                         (isExactMatch ? p.InstrumentName.ToLower() == search : p.InstrumentName.ToLower().Contains(search))) ||
                        (!string.IsNullOrEmpty(p.ProductName) &&
                         (isExactMatch ? p.ProductName.ToLower() == search : p.ProductName.ToLower().Contains(search))))
                    .Select(p => p.Id)
                    .ToHashSet();

                if (matchingProductIds.Any())
                {
                    // Include bookings that match product search criteria
                    bookingsQuery = bookingsQuery.Where(b => matchingProductIds.Contains(b.ProductId));
                }
            }

            // Step 11: Filter bookings to only include those with valid products
            var validProductIds = products.Keys.ToHashSet();
            bookingsQuery = bookingsQuery.Where(b => validProductIds.Contains(b.ProductId));

            // Step 12: Order by Updated_At
            bookingsQuery = bookingsQuery.OrderByDescending(c => c.Updated_At);

            // Step 13: Materialize bookings into memory for grouping
            var bookingList = await bookingsQuery.ToListAsync();

            if (!bookingList.Any())
            {
                return new PagedResponse<IReadOnlyList<IBISecurity>>(
                    "Success",
                    new List<IBISecurity>(),
                    0,
                    filter.Page,
                    filter.Page_Size,
                    null,
                    null
                );
            }

            // Step 14: Fetch SubPortfolio names
            var subPortfolioIds = bookingList
                .Where(b => b.SubPortfolioId.HasValue)
                .Select(b => b.SubPortfolioId.Value)
                .Distinct()
                .ToList();

            var subPortfolios = new Dictionary<Guid, string>();
            if (subPortfolioIds.Any())
            {
                var subPortfolioList = await _repoSubPortfolio.GetAsync(sp => subPortfolioIds.Contains(sp.Id));
                subPortfolios = subPortfolioList.ToDictionary(sp => sp.Id, sp => sp.SubPortfolioName);
            }

            // Step 15: Group by ProductId and SubPortfolioId, then project to IBISecurity
            var grouped = bookingList
                .GroupBy(b => new { b.ProductId, b.SubPortfolioId })
                .Select(g =>
                {
                    var sample = g.OrderByDescending(x => x.Updated_At).First();
                    var product = products[sample.ProductId];

                    // ============================================================
                    // CORRECTED: Calculate totals from ALL bookings in the group
                    // ============================================================
                    var totalFaceValue = g
                    .Where(x => x.SettlementStatus == SettlementStatus.Settled)
                    .Sum(x => x.FaceValue);

                    // CORRECTED: Use BookValue property, not Consideration
                    // BookValue = FaceValue + Premium - Discount (per Dome Doc)
                    // If BookValue is not populated, fall back to calculation:
                    // BookValue = FaceValue + Discount_Premium (where Discount_Premium is positive for premium, negative for discount)
                    var totalBookValue = g
                    .Where(x => x.SettlementStatus == SettlementStatus.Settled)
                    .Sum(x => x.BookValue != 0
                        ? x.BookValue
                        : x.FaceValue + x.Discount_Premium);

                    // ============================================================
                    // CORRECTED: SettlementStatus calculations using proper BookValue
                    // ============================================================
                    var settledBookValue = g
                        .Where(x => x.SettlementStatus == SettlementStatus.Settled)
                        .Sum(x => x.BookValue != 0
                            ? x.BookValue
                            : x.FaceValue + x.Discount_Premium);

                    var unsettledBookValue = g
                        .Where(x => x.SettlementStatus == SettlementStatus.UnSettled)
                        .Sum(x => x.BookValue != 0
                            ? x.BookValue
                            : x.FaceValue + x.Discount_Premium);

                    decimal weightedAveragePrice;

                    // ============================================================
                    // CORRECTED: WeightedAveragePrice calculation per Dome Doc
                    // Formula: Weighted Average = (Total Book Value / Total Face Value) * 100
                    // This should use the GROUPED totals, not just the sample
                    // ============================================================
                       //weightedAveragePrice = totalFaceValue != 0
                       // ? (totalBookValue / totalFaceValue) * 100
                       // : 0;


                    if (totalFaceValue > 0)
                    {
                        // Long position - calculate WA normally
                        weightedAveragePrice = (totalBookValue / totalFaceValue) * 100;
                    }
                    else if (totalFaceValue < 0)
                    {
                        // Short position - no WA applies
                        weightedAveragePrice = 0;
                    }
                    else
                    {
                        // Zero position
                        weightedAveragePrice = 0;
                    }

                    return new IBISecurity
                    {
                        InstrumentCode = product.SecurityCode,
                        InstrumentName = product.InstrumentName,
                        ProductName = product.ProductName,
                        MaturityDate = product.MaturityDate,

                        // CORRECTED: Use grouped totals
                        FaceValue = totalFaceValue,
                        BookValue = totalBookValue, // Was: totalConsideration (WRONG)

                        DirtyPrice = sample.DirtyPrice,
                        CouponRate = product.CouponRate,
                        WeightedAveragePrice = Math.Round(weightedAveragePrice, 12), // CORRECTED: Uses grouped totals

                        Status = product.State.ToString(),
                        LastDate = DateOnly.FromDateTime(sample.Updated_At),

                        PortfolioCategory = sample.Portfolio_Type_Category,
                        SubPortfolioCategory = sample.Portfolio_Type_Sub_Category,
                        SubPortfolioId = sample.SubPortfolioId?.ToString(),
                        SubPortfolioName = sample.SubPortfolioId.HasValue && subPortfolios.ContainsKey(sample.SubPortfolioId.Value)
                            ? subPortfolios[sample.SubPortfolioId.Value]
                            : null,

                        // CORRECTED: Settlement values using proper BookValue
                        SettledBookValue = settledBookValue,
                        UnsettledBookValue = unsettledBookValue,
                        TotalBookValue = settledBookValue + unsettledBookValue
                    };
                })
                .ToList();

            //grouped = grouped
            //    .GroupBy(x => x.InstrumentCode)
            //    .Select(g => g
            //        .OrderByDescending(x => x.LastDate)
            //        .ThenByDescending(x => x.SubPortfolioId)
            //        .First())
            //    .ToList();

            // Step 16: Apply Pagination
            var totalCount = grouped.Count;
            var pagedResult = grouped
                .Skip((filter.Page - 1) * filter.Page_Size)
                .Take(filter.Page_Size)
                .ToList();

            // Step 17: Generate CSV if requested (use full result, not paged)
            string csv = null;
            string downloadUrl = null;

            if (filter.DownloadAsCsv)
            {
                csv = CsvExporter.ToCsv(grouped);

                var fileName = $"IBISecurities_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
                var filePath = Path.Combine(_env.WebRootPath, "downloads", fileName);

                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                await File.WriteAllTextAsync(filePath, csv);

                var baseUrl = _httpContextAccessor.HttpContext?.Request?.Host.Value;
                var scheme = _httpContextAccessor.HttpContext?.Request?.Scheme;
                downloadUrl = $"{scheme}://{baseUrl}/downloads/{fileName}";
            }

            // ── Step 18a: Weighted Average Yield (WAY) — computed on full dataset ─────────
            // Uses the complete `grouped` list (before pagination) so WAY is correct
            // regardless of which page is being viewed.
            //
            // Level 1: Sub-Portfolio WAY = Σ(InstrumentBV × CouponRate) / ΣInstrumentBV
            // Level 2: Portfolio WAY     = Σ(SubPortfolioBV × L1WAY)    / ΣSubPortfolioBV
            // Level 3: Enterprise WAY   = Σ(PortfolioBV   × L2WAY)     / ΣPortfolioBV
            var wayInstruments = grouped
                .Where(i => i.BookValue > 0 && i.CouponRate.HasValue && i.CouponRate.Value > 0)
                .ToList();

            // Level 1 — one entry per sub-portfolio
            var subPortfolioWays = wayInstruments
                .GroupBy(i => i.SubPortfolioId ?? string.Empty)
                .Select(g =>
                {
                    var totalBV = g.Sum(i => i.BookValue);
                    var weightedYield = totalBV > 0
                        ? g.Sum(i => i.BookValue * i.CouponRate!.Value) / totalBV
                        : 0m;
                    var sample = g.First();
                    return new SubPortfolioWay
                    {
                        SubPortfolioId = sample.SubPortfolioId,
                        SubPortfolioName = sample.SubPortfolioName,
                        PortfolioCategory = sample.PortfolioCategory,
                        TotalBookValue = Math.Round(totalBV, 12),
                        WeightedAverageYield = Math.Round(weightedYield, 12) // was 4
                    };
                })
                .ToList();

            // Level 2 — one entry per portfolio category (HTM, FVOCI, FVPL)
            var portfolioWays = subPortfolioWays
                .GroupBy(sp => sp.PortfolioCategory)
                .Select(g =>
                {
                    var totalBV = g.Sum(sp => sp.TotalBookValue);
                    var weightedYield = totalBV > 0
                        ? g.Sum(sp => sp.TotalBookValue * sp.WeightedAverageYield) / totalBV
                        : 0m;
                    return new PortfolioWay
                    {
                        Category = g.Key,
                        TotalBookValue = Math.Round(totalBV, 12),
                        WeightedAverageYield = Math.Round(weightedYield, 12) // was 4
                    };
                })
                .ToList();

            // Level 3 — single enterprise-wide WAY
            var enterpriseTotalBV = portfolioWays.Sum(p => p.TotalBookValue);
            var enterpriseWay = enterpriseTotalBV > 0
                ? portfolioWays.Sum(p => p.TotalBookValue * p.WeightedAverageYield) / enterpriseTotalBV
                : 0m;

            var waySummary = new WaySummary
            {
                SubPortfolios = subPortfolioWays,
                Portfolios = portfolioWays,
                EnterpriseWay = Math.Round(enterpriseWay, 12), // was 4
                EnterpriseTotalBookValue = Math.Round(enterpriseTotalBV, 12)
            };

            // Step 18: Return response
            return new PagedResponse<IReadOnlyList<IBISecurity>>(
                "Success",
                pagedResult,
                totalCount,
                filter.Page,
                filter.Page_Size,
                csv,
                downloadUrl,
                waySummary
            );
        }

        public async Task<PagedResponse<IReadOnlyList<MarkToMarketInstrument>>> GetInterestBearingMtmInstruments(GetSecurityBookingFilters filter, AppUser user)
        {
            var records = await _repoMtmInstrument.GetAllQueryable(x => x.ProductType == ProductType.InterestBearing);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            List<string> searchMatchedSecurityNames = null;

            if (!string.IsNullOrEmpty(filter.Search))
            {
                var searchTerm = filter.Search.Trim().ToLower();
                var matchingProducts = await _repoProduct.GetAsync(p =>
                    p.ProductType == ProductType.InterestBearing &&
                    (
                        // Search by instrument code
                        (!string.IsNullOrWhiteSpace(p.SecurityCode) && p.SecurityCode.ToLower().Contains(searchTerm)) ||
                        // Search by instrument name variants
                        (!string.IsNullOrWhiteSpace(p.InstrumentName) && p.InstrumentName.ToLower().Contains(searchTerm)) ||
                        (!string.IsNullOrWhiteSpace(p.SecurityName) && p.SecurityName.ToLower().Contains(searchTerm))
                    ));

                searchMatchedSecurityNames = matchingProducts
                    .Select(p => p.SecurityName)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct()
                    .ToList();

                if (searchMatchedSecurityNames.Count == 0)
                {
                    return new PagedResponse<IReadOnlyList<MarkToMarketInstrument>>(
                        "Success",
                        new List<MarkToMarketInstrument>(),
                        0,
                        filter.Page,
                        filter.Page_Size);
                }

                records = records.Where(c => searchMatchedSecurityNames.Contains(c.InstrumentName));
            }

            records = GenericFilters<MarkToMarketInstrument>
                .ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            var filteredResult = records.ToList();

            var allMtmInstrumentNames = await (await _repoMtmInstrument.GetAllQueryable(x => x.ProductType == ProductType.InterestBearing))
                .Select(x => x.InstrumentName)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToListAsync();

            var instrumentNamesWithMtm = allMtmInstrumentNames
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var interestBearingProducts = await _repoProduct.GetAsync(p => p.ProductType == ProductType.InterestBearing);

            if (searchMatchedSecurityNames is not null)
                interestBearingProducts = interestBearingProducts
                    .Where(p => searchMatchedSecurityNames.Contains(p.SecurityName))
                    .ToList();

            var productsWithoutMtm = interestBearingProducts
                .Where(p => !string.IsNullOrWhiteSpace(p.SecurityName) && !instrumentNamesWithMtm.Contains(p.SecurityName))
                .ToList();

            if (productsWithoutMtm.Count > 0)
            {
                var candidateProductIds = productsWithoutMtm
                    .Where(p => p.State == ProductState.Active)
                    .Select(p => p.Id)
                    .ToList();

                var candidateBookings = await _repo.GetAsync(b =>
                    candidateProductIds.Contains(b.ProductId) &&
                    (b.BookingTransactionType == BookingTransactionType.Buy ||
                     b.BookingTransactionType == BookingTransactionType.Sell) &&
                    (b.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                     b.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI));

                var latestBookingByProductId = candidateBookings
                    .GroupBy(b => b.ProductId)
                    .Select(g => g.OrderByDescending(x => x.Updated_At).First())
                    .ToDictionary(b => b.ProductId, b => b);

                var syntheticInstruments = productsWithoutMtm
                    .Where(p => latestBookingByProductId.ContainsKey(p.Id))
                    .Select(p =>
                    {
                        var booking = latestBookingByProductId[p.Id];
                        return new MarkToMarketInstrument
                        {
                            Id = Guid.NewGuid(),
                            InstrumentName = p.SecurityName,
                            InstrumentCode = p.SecurityCode,
                            ProductType = ProductType.InterestBearing,
                            RevaluationDate = booking.ValueDate,
                            PreviousPrice = booking.Price,
                            NewPrice = booking.Price,
                            CurrentPrice = booking.Price,
                            MtmAdjustmentAmount = booking.Mtm_Adjustment_Amount,
                            GainOrLossAmount = booking.Mtm_Adjustment_Amount,
                            Updated_At = booking.Updated_At,
                            Created_By_Id = booking.Created_By_Id,
                            Created_By_Branch = booking.Created_By_Branch,
                            Approved_By_Id = booking.Approved_By_Id,
                            Approved_By_Branch_Id = booking.Approved_By_Branch_Id,
                        };
                    })
                    .AsQueryable();

                syntheticInstruments = GenericFilters<MarkToMarketInstrument>
                    .ApplyOwnerFilter(filter.Filter_by, user, syntheticInstruments);

                if (filter.Start_Date is not null)
                    syntheticInstruments = syntheticInstruments.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

                if (filter.End_Date is not null)
                    syntheticInstruments = syntheticInstruments.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

                filteredResult.AddRange(syntheticInstruments.ToList());
            }

            var instrumentNames = filteredResult
                .Select(x => x.InstrumentName)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();

            var productsBySecurityName = (await _repoProduct.GetAsync(p => instrumentNames.Contains(p.SecurityName)))
                .GroupBy(p => p.SecurityName)
                .ToDictionary(g => g.Key, g => g.First());

            var productIds = productsBySecurityName.Values.Select(p => p.Id).Distinct().ToList();
            var latestBookingsByProductId = (await _repo.GetAsync(b => productIds.Contains(b.ProductId)))
                .GroupBy(b => b.ProductId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Updated_At).First());

            if (filter.Portfolio_Category_In is not null && filter.Portfolio_Category_In.Length > 0)
            {
                var allowedCategories = filter.Portfolio_Category_In.ToHashSet();
                filteredResult = filteredResult
                    .Where(item =>
                        productsBySecurityName.TryGetValue(item.InstrumentName, out var product) &&
                        latestBookingsByProductId.TryGetValue(product.Id, out var booking) &&
                        allowedCategories.Contains(booking.Portfolio_Type_Category))
                    .ToList();
            }

            foreach (var item in filteredResult)
            {
                if (!productsBySecurityName.TryGetValue(item.InstrumentName, out var product))
                    continue;

                item.InstrumentCode = product.SecurityCode;
                item.Status = product.State.ToString();
                item.CurrentPrice = item.NewPrice ?? item.PreviousPrice;

                // Synthesized entries (active holding, not yet revalued) have no real MTM
                // record — leave LastMtmDate null instead of claiming one happened.
                if (item.MarkToMarketRequestId != Guid.Empty)
                    item.LastMtmDate = item.Updated_At;

                if (latestBookingsByProductId.TryGetValue(product.Id, out var booking))
                {
                    item.Category = booking.Portfolio_Type_Category.ToString();
                }
            }

            var dedupedResult = filteredResult
                .GroupBy(x => !string.IsNullOrWhiteSpace(x.InstrumentCode) ? x.InstrumentCode : x.InstrumentName)
                .Select(g => g
                    .OrderByDescending(x => x.RevaluationDate)
                    .ThenByDescending(x => x.Updated_At)
                    .ThenByDescending(x => x.Id)
                    .First())
                .ToList();

            dedupedResult = dedupedResult.OrderByDescending(x => x.Updated_At).ToList();

            var count = dedupedResult.Count;
            var pagedResult = dedupedResult
                .Skip((filter.Page - 1) * filter.Page_Size)
                .Take(filter.Page_Size)
                .ToList();

            return new PagedResponse<IReadOnlyList<MarkToMarketInstrument>>(
                "Success",
                pagedResult,
                count,
                filter.Page,
                filter.Page_Size);
        }

        public static class DICsvExporter
        {
            public static string ToCsv(IEnumerable<DISecurity> items)
            {
                var csv = new StringBuilder();
                csv.AppendLine("InstrumentName,MaturityDate,DaysToMaturity,BookValue,FaceValue,Yield,WeightedAverageDiscountRate,WeightedAverageYield,Status,LastDate");

                foreach (var item in items)
                {
                    csv.AppendLine(
                        $"{item.InstrumentName}," +
                        $"{item.MaturityDate}," +
                        $"{item.DaysToMaturity}," +
                        $"{item.BookValue}," +
                        $"{item.FaceValue}," +
                        $"{item.Yield}," +
                        $"{item.WeightedAverageDiscountRate}," +
                        $"{item.WeightedAverageYield}," +
                        $"{item.Status}," +
                        $"{item.LastDate:yyyy-MM-dd}"
                    );
                }

                return csv.ToString();
            }
        }


        public async Task<PagedResponse<IReadOnlyList<DISecurity>>> GetAllDISecurities(GetSecurityBookingFilters filter, AppUser user)
        {
            // Step 1: Get all security bookings
            var bookings = await _repo.GetAllQueryable(null, null, null);
            bookings = bookings.OrderByDescending(c => c.Updated_At).AsQueryable();

            // Step 2: Apply Search Filters
            var matchingProductIds = new List<Guid>();
            if (!string.IsNullOrEmpty(filter.Search))
            {
                var search = filter.Search.ToLower();
                var isExactMatch = filter.FilterParam == 0;

                // Pre-fetch products that match search criteria on InstrumentName/ProductName
                var allNonInterestBearingProducts = await _repoProduct.GetAsync(p =>
                    p.ProductType == ProductType.NonInterestBearing);

                if (filter.Status_In is not null && filter.Status_In.Length > 0)
                {
                    allNonInterestBearingProducts = allNonInterestBearingProducts
                        .Where(p => filter.Status_In.Contains(p.State))
                        .ToList();
                }

                matchingProductIds = allNonInterestBearingProducts
                    .Where(p =>
                        (!string.IsNullOrEmpty(p.InstrumentName) &&
                         (isExactMatch ? p.InstrumentName.ToLower() == search : p.InstrumentName.ToLower().Contains(search))) ||
                        (!string.IsNullOrEmpty(p.ProductName) &&
                         (isExactMatch ? p.ProductName.ToLower() == search : p.ProductName.ToLower().Contains(search))))
                    .Select(p => p.Id)
                    .ToList();

                // Apply search on booking fields OR product fields
                if (filter.FilterParam == 0)
                {
                    bookings = bookings.Where(c => 
                        c.SecurityCode.ToLower() == search ||
                        (matchingProductIds.Any() && matchingProductIds.Contains(c.ProductId)));
                }
                else if (filter.FilterParam == 1)
                {
                    bookings = bookings.Where(c => 
                        c.SecurityName.ToLower().Contains(search) ||
                        (matchingProductIds.Any() && matchingProductIds.Contains(c.ProductId)));
                }
                else
                {
                    bookings = bookings.Where(c => 
                        c.SecurityCode.ToLower() == search ||
                        c.SecurityName.ToLower().Contains(search) ||
                        (matchingProductIds.Any() && matchingProductIds.Contains(c.ProductId)));
                }
            }

            // Step 3: Apply owner, date, and product type filters
            bookings = GenericFilters<SecurityBooking>.ApplyOwnerFilter(filter.Filter_by, user, bookings);

            if (filter.Start_Date is not null)
                bookings = bookings.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                bookings = bookings.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            if (filter.ProductType is not null)
                bookings = bookings.Where(c => c.ProductType == filter.ProductType.Value);


            if (filter.Portfolio_Category_In is not null && filter.Portfolio_Category_In.Length > 0)
            {
                bookings = bookings.Where(c =>
                    filter.Portfolio_Category_In.Contains(c.Portfolio_Type_Category));
            }


            // Step 3.3: Filter for discount instruments with Buy/Sell transactions only
            bookings = bookings.Where(b =>
              b.ProductType == ProductType.NonInterestBearing &&
                b.BookingTransactionType == BookingTransactionType.Buy ||
                b.BookingTransactionType == BookingTransactionType.Sell);

            // Step 4: Get related products (only Discount Instruments)
            var productIds = bookings.Select(x => x.ProductId).Distinct().ToList();

            var productsList = new List<Product>();

            if (filter.Status_In is not null && filter.Status_In.Length > 0)
            {
                productsList = await _repoProduct.GetAsync(p =>
                productIds.Contains(p.Id) && p.ProductType == ProductType.NonInterestBearing &&
                filter.Status_In.Contains(p.State));
            }

            else
            {
                productsList = await _repoProduct.GetAsync(p =>
                productIds.Contains(p.Id) && p.ProductType == ProductType.NonInterestBearing);
            }

            //var productsList = await _repoProduct.GetAsync(p =>
            //    productIds.Contains(p.Id) && p.ProductType == ProductType.NonInterestBearing &&
            //    p.State == ProductState.Active); // ✅ Only Active products

            var products = productsList.ToDictionary(p => p.Id, p => p);

            // Step 4.5: Fetch SubPortfolio names
            var subPortfolioIds = bookings
                .Where(b => b.SubPortfolioId.HasValue)
                .Select(b => b.SubPortfolioId.Value)
                .Distinct()
                .ToList();

            var subPortfolios = new Dictionary<Guid, string>();
            if (subPortfolioIds.Any())
            {
                var subPortfolioList = await _repoSubPortfolio.GetAsync(sp => subPortfolioIds.Contains(sp.Id));
                subPortfolios = subPortfolioList.ToDictionary(sp => sp.Id, sp => sp.SubPortfolioName);
            }

            var now = DateOnly.FromDateTime(DateTime.UtcNow);

            var settledBookValue = bookings
                .Where(x => x.SettlementStatus == SettlementStatus.Settled)
                .Sum(x => x.FaceValue);

            var unsettledBookValue = bookings
                .Where(x => x.SettlementStatus == SettlementStatus.UnSettled)
                .Sum(x => x.FaceValue);

            var totalBookValue = settledBookValue + unsettledBookValue;

            // Step 5: Project to DISecurity
            var disSecurities = bookings
                .AsEnumerable() // Switch to in-memory so we can use dictionary
                .Where(b => products.ContainsKey(b.ProductId))
                .Select(b =>
                {
                    var product = products[b.ProductId];
                    var maturityDate = product.MaturityDate;
                    var transactionDate = b.TradeDate;
                    var faceValue = b.FaceValue;
                    var yield = b.Yield;
                    var bookValue = b.Consideration;
                    var daysToMaturity = (maturityDate.ToDateTime(new TimeOnly()) - transactionDate.ToDateTime(new TimeOnly())).Days;

                    // Prevent divide by zero
                    decimal weightedDiscountRate = 0;

                    // Assume maturityDate is a DateTime (e.g., DateTime maturityDate = ...;)
                    int year = maturityDate.Year;
                    int daysInYear = DateTime.IsLeapYear(year) ? 366 : 365;

                    if (daysToMaturity > 0 && faceValue != 0)
                    {
                        weightedDiscountRate = (daysInYear * (faceValue - bookValue)) / (daysToMaturity * faceValue) * 100;
                    }

                    return new DISecurity
                    {
                        InstrumentName = product.InstrumentName,
                        ProductName = product.ProductName,
                        MaturityDate = product.MaturityDate.ToString("yyyy-MM-dd"),
                        DaysToMaturity = daysToMaturity.ToString(),
                        BookValue = bookValue,
                        FaceValue = faceValue,
                        Yield = b.Yield,
                        WeightedAverageDiscountRate = Math.Round(weightedDiscountRate, 12), // was 2
                        WeightedAverageYield = Math.Round(bookValue / faceValue * 100, 12), // was 2
                        //Status = product.State == ProductState.Active? "Active" : "Inactive",
                        Status = product.State.ToString(),
                        LastDate = DateOnly.FromDateTime(b.Updated_At),
                        PortfolioCategory = b.Portfolio_Type_Category,
                        SubPortfolioId = b.SubPortfolioId?.ToString(),
                        SubPortfolioName = b.SubPortfolioId.HasValue && subPortfolios.ContainsKey(b.SubPortfolioId.Value) 
                            ? subPortfolios[b.SubPortfolioId.Value] 
                            : null,
                        settledBookValue = settledBookValue,
                        UnsettledBookValue = unsettledBookValue,
                        TotalBookValue = totalBookValue
                    };
                })
                .ToList();

            // Step 6: Paginate
            var count = disSecurities.Count;
            var pagedResult = disSecurities
                .Skip((filter.Page - 1) * filter.Page_Size)
                .Take(filter.Page_Size)
                .ToList();

            string csv = null;
            string downloadUrl = null;
            if (filter.DownloadAsCsv)
            {
                csv = DICsvExporter.ToCsv(pagedResult); // full result

                var fileName = $"DISecurities_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
                var filePath = Path.Combine(_env.WebRootPath, "downloads", fileName);

                // Ensure the directory exists
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));

                await File.WriteAllTextAsync(filePath, csv);

                // Set the download URL
                var baseUrl = _httpContextAccessor.HttpContext?.Request?.Host.Value;
                var scheme = _httpContextAccessor.HttpContext?.Request?.Scheme;
                downloadUrl = $"{scheme}://{baseUrl}/downloads/{fileName}";
            }

            return new PagedResponse<IReadOnlyList<DISecurity>>("Success", pagedResult, count, filter.Page, filter.Page_Size, csv, downloadUrl);
        }



        public async Task<AppResponse<object>> GetStats(GetSecurityBookingFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var analytics = new Dictionary<string, int>
            {
                { "All", records.Count() }
            };

            return new AppResponse<object>(analytics, "Stats");
        }

        public async Task<AppResponse<SecurityBooking>> GetDetails(Guid id)
        {
            var record = await _repo.GetBy(c => c.Id == id || c.SecurityBookingRequestId == id);
            if (record is null)
                throw new ValidationException("Record not found");

            //SecurityBookingDetailsModel model = new()
            //{
            //    Id = record.Id,
            //    SecurityBookingRequestId = record.SecurityBookingRequestId,
            //    ProductId = record.ProductId,
            //    BookingType = record.BookingType,
            //    Portfolio_Type_Category = record.Portfolio_Type_Category,
            //    Portfolio_Type_Sub_Category = record.Portfolio_Type_Sub_Category,
            //    TradeDate = record.TradeDate,
            //    ValueDate = record.ValueDate,
            //    Depository = record.Depository,
            //    FaceValue = record.FaceValue,
            //    Price = record.Price,
            //    Narration = record.Narration,
            //    Consideration = record.Consideration,
            //    CustomerPortfolioId = record.CustomerPortfolioId,
            //    SubAccountId = record.SubAccountId,
            //    CounterPartyId = record.CounterPartyId,
            //    CounterPartyName = record.CounterPartyName,

            //    DiscountRate = record.DiscountRate,
            //    DiscountValue = record.DiscountValue,
                
              
            //};

            //record.RecentlyUpdated = false;
            //record.RecentlyUpdatedMeta = null;
            //await _repo.UpdateAsync(record);

            return new AppResponse<SecurityBooking>(record, "Security booking details", null);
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

            var totalSecurityValue = securityrecords
                    .Where(c => c.BookingTransactionType != BookingTransactionType.ThirdParty
                             && c.BookingTransactionType != BookingTransactionType.SoloTrade
                             && c.BookingTransactionType != BookingTransactionType.Settlement)
                    .Sum(c => c.Position);

            var settledBookValue = securityrecords
                    .Where(c => c.BookingTransactionType != BookingTransactionType.ThirdParty
                             && c.BookingTransactionType != BookingTransactionType.SoloTrade
                             && c.BookingTransactionType != BookingTransactionType.Settlement
                             && c.SettlementStatus == SettlementStatus.Settled)
                    .Sum(c => c.Position);

            var unSettledBookValue = securityrecords
                    .Where(c => c.BookingTransactionType != BookingTransactionType.ThirdParty
                             && c.BookingTransactionType != BookingTransactionType.SoloTrade
                             && c.BookingTransactionType != BookingTransactionType.Settlement
                               && c.SettlementStatus == SettlementStatus.UnSettled)
                    .Sum(c => c.Position);


            var totalFVPL = securityrecords.Where(c => c.Portfolio_Type_Category == Portfolio_Type_Category.FVPL).Sum(c => c.Position);

            var totalFVOCI = securityrecords.Where(c => c.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI).Sum(c => c.Position);

            var totalAVP = securityrecords.Where(c => c.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost).Sum(c => c.Position);

            // ── Weighted Average Yield (WAY) per portfolio category ──────────────────────
            // WAY = Σ(Position × CouponRate) / ΣPosition
            // CouponRate lives on the product master, not on SecurityBooking (booking field is
            // never populated). Fetch from _repoProduct and join in-memory — same approach
            // used by GetAllIBISecurities.
            var wayBookings = securityrecords
                .Where(c => c.BookingTransactionType != BookingTransactionType.ThirdParty
                         && c.BookingTransactionType != BookingTransactionType.SoloTrade
                         && c.BookingTransactionType != BookingTransactionType.Settlement
                         && c.Position > 0)
                .Select(c => new { c.Portfolio_Type_Category, c.Position, c.ProductId })
                .ToList();

            // Fetch CouponRate from the product master (the authoritative source)
            var wayProductIds = wayBookings.Select(b => b.ProductId).Distinct().ToList();
            var wayProducts = (await _repoProduct.GetAsync(p => wayProductIds.Contains(p.Id)))
                .Where(p => p.CouponRate.HasValue && p.CouponRate.Value > 0)
                .ToDictionary(p => p.Id, p => p.CouponRate!.Value);

            // Join coupon rate from product into each booking record
            var wayByCategory = wayBookings
                .Where(b => wayProducts.ContainsKey(b.ProductId))
                .Select(b => new { b.Portfolio_Type_Category, b.Position, CouponRate = wayProducts[b.ProductId] })
                .ToList();

            var fvplWayRecords = wayByCategory.Where(r => r.Portfolio_Type_Category == Portfolio_Type_Category.FVPL).ToList();
            var fvociWayRecords = wayByCategory.Where(r => r.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI).ToList();
            var htmWayRecords = wayByCategory.Where(r => r.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost).ToList();

            var fvplBV = fvplWayRecords.Sum(r => r.Position);
            var fvociBV = fvociWayRecords.Sum(r => r.Position);
            var htmBV = htmWayRecords.Sum(r => r.Position);

            var fvplWay = fvplBV > 0 ? fvplWayRecords.Sum(r => r.Position * r.CouponRate) / fvplBV : 0m;
            var fvociWay = fvociBV > 0 ? fvociWayRecords.Sum(r => r.Position * r.CouponRate) / fvociBV : 0m;
            var htmWay = htmBV > 0 ? htmWayRecords.Sum(r => r.Position * r.CouponRate) / htmBV : 0m;

            // Enterprise WAY = Σ(CategoryBV × CategoryWAY) / ΣCategoryBV
            var enterpriseBV = fvplBV + fvociBV + htmBV;
            var enterpriseWay = enterpriseBV > 0
                ? (fvplBV * fvplWay + fvociBV * fvociWay + htmBV * htmWay) / enterpriseBV
                : 0m;

            var analytics = new Dictionary<string, object>();
            analytics.Add("All Securities", new { TotalValue = totalSecurityValue });

            analytics.Add("Settled Book Value", new { Value = settledBookValue });
            analytics.Add("Unsettled Book Value", new { Value = unSettledBookValue });
            analytics.Add("Total Booked Value", new { TotalValue = totalSecurityValue });

            analytics.Add("Fair Value Through Profit or Loss Portfolio", new { TotalValue = totalFVPL, WeightedAverageYield = Math.Round(fvplWay, 4) });
            analytics.Add("Fair Value Through Other Comprehensive Income Portfolio", new { TotalValue = totalFVOCI, WeightedAverageYield = Math.Round(fvociWay, 4) });
            analytics.Add("Amortised Cost (HTM) Portfolio", new { TotalValue = totalAVP, WeightedAverageYield = Math.Round(htmWay, 4) });
            analytics.Add("Enterprise Weighted Average Yield", new { WeightedAverageYield = Math.Round(enterpriseWay, 4), TotalBookValue = Math.Round(enterpriseBV, 12) });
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

            //var totalSecurityValue = records.Sum(c => c.Position);

            var totalInterestBearing = records.Where(c => c.ProductType == ProductType.InterestBearing 
                                && c.BookingTransactionType != BookingTransactionType.ThirdParty
                                && c.BookingTransactionType != BookingTransactionType.SoloTrade
                                && c.BookingTransactionType != BookingTransactionType.Settlement).Sum(c => c.Position);

            var totalNonInterestBearing = records.Where(c => c.ProductType == ProductType.NonInterestBearing 
                             && c.BookingTransactionType != BookingTransactionType.ThirdParty
                             && c.BookingTransactionType != BookingTransactionType.SoloTrade
                             && c.BookingTransactionType != BookingTransactionType.Settlement).Sum(c => c.Position);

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

        public async Task<PagedResponse<IReadOnlyList<SecurityTransaction>>> GetTransactionReport(GetSecurityTransactionFilters filter, AppUser user)
        {
            var records = await _repoSecurityTransaction.GetAllQueryable(null, null, null);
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

            records = GenericFilters<SecurityTransaction>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<SecurityTransaction>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<SecuritiesPurchaseDto>> GetTransactionDetails(Guid id)
        {
            var securityTransaction = await _repoSecurityTransaction
                .GetBy(c => c.Id == id || c.SecurityBookingId == id);

            if (securityTransaction is null)
                throw new ValidationException("Security transaction not found.");

            var securityBooking = await _repo
                .GetBy(c => c.Id == securityTransaction.SecurityBookingId) ?? new SecurityBooking();

            SubPortfolio subPortfolio = null;
            if (securityBooking.SubPortfolioId.HasValue)
            {
                subPortfolio = await _repoSubPortfolio.GetBy(sp => sp.Id == securityBooking.SubPortfolioId.Value);
            }

            var record = new SecuritiesPurchaseDto
            {
                Issuer = securityBooking.Issuer,
                Description = securityTransaction.SecurityName,
                MaturityDate = securityBooking.MaturityDate,
                CouponRate = securityTransaction.CouponRate,
                Currency = securityTransaction.Currency,
                Yield = securityTransaction.Yield,
                DirtyPrice = securityTransaction.DirtyPrice,
                AccruedInterest = securityTransaction.AccruedInterest,
                Counterparty = securityBooking.CounterPartyName,
                PortfolioCategory = securityBooking.Portfolio_Type_Category.ToString(),
                PortfolioSubCategory = subPortfolio?.SubPortfolioName ?? string.Empty,
                TradeDate = securityTransaction.TradeDate,
                ValueDate = securityTransaction.ValueDate,
                FaceValue = securityTransaction.FaceValue,
                Price = securityTransaction.Price,
                Narration = securityTransaction.Narration,
                Consideration = securityTransaction.Consideration,
                SecurityCode = securityTransaction.SecurityCode,
                SecurityName = securityTransaction.SecurityName,
                BookingTransactionType = securityTransaction.BookingTransactionType
            };

            return new AppResponse<SecuritiesPurchaseDto>(record, message: "Security booking details retrieved successfully.");
        }

        // ══════════════════════════════════════════════════════════════════════════
        // GET v1/booking/overview
        // Drives the full dashboard overview screen (Bank Position, Bank Wide Data,
        // Holdings Allocation, Trading Activity, Portfolio Summary).
        // ══════════════════════════════════════════════════════════════════════════
        public async Task<AppResponse<PortfolioOverviewResponse>> GetPortfolioOverview(SecurityStatsFilter filter, AppUser user)
        {
            // ── 1. Load & materialize all booking records once ────────────────────
            var allBookings = (await _repo.GetAllQueryable(null, null, null)).ToList();

            // Core bookings — exclude internal/operational types that shouldn't affect
            // portfolio position (ThirdParty, SoloTrade, Settlement pass-throughs).
            var coreBookings = allBookings
                .Where(c => c.BookingTransactionType != BookingTransactionType.ThirdParty
                         && c.BookingTransactionType != BookingTransactionType.SoloTrade
                         && c.BookingTransactionType != BookingTransactionType.Settlement)
                .ToList();

            // Apply date filter by ValueDate (actual trade date). All downstream sections
            // — Bank Position, Bank Wide Data, Holdings Allocation, Trading Activity,
            // Portfolio Summary — are scoped to this filtered set.

            var filteredBookings = coreBookings.AsEnumerable();
            var scopedBookings = coreBookings.AsEnumerable();

            if (filter?.Start_Date is not null)
                filteredBookings = filteredBookings.Where(c => c.ValueDate >= DateOnly.FromDateTime(filter.Start_Date.Value));
            if (filter?.End_Date is not null)
                filteredBookings = filteredBookings.Where(c => c.ValueDate <= DateOnly.FromDateTime(filter.End_Date.Value));
            var dateFilteredBookings = filteredBookings.ToList();

            // Classify by POSITION STATE, not by the initiating trade type. A short sale creates a
            // Sell-typed booking that stays an OPEN position (FaceValue != 0) until it is covered, so an
            // open short must render as a holding — not be hidden as a realized sale. Only a fully-closed
            // (FaceValue == 0) Sell booking is a realized sell.
            // SEC-214/SEC-291: a holding renders only while it has a LIVE position — face value OR a
            // residual cost basis. A long fully sold zeroes both (see
            // PortFolioBalancing.porfolioUpdateForSell), so it drops off instead of lingering as a
            // stale zero row. Open shorts (FaceValue != 0, BookValue == 0) still render; positions
            // tracked purely by book value (FaceValue == 0, BookValue != 0) still render.
            // A fully MATURED position (MaturityProcessingStatus.Completed) is the one exception:
            // it also goes flat, but stays visible as a zero-balance row rather than disappearing —
            // the instrument and its trade history remain auditable after MaturityProcessorService
            // closes it out.
            var holdingBookings = dateFilteredBookings
                .Where(c => (c.BookingTransactionType != BookingTransactionType.Sell || c.FaceValue != 0m)
                         && (c.FaceValue != 0m || c.BookValue != 0m || c.Consideration != 0m
                             || c.MaturityProcessingStatus == MaturityProcessingStatus.Completed))
                .ToList();

            // Sell bookings — realized P&L only: fully-covered (closed) short-sale bookings.
            var sellBookings = dateFilteredBookings
                .Where(c => c.BookingTransactionType == BookingTransactionType.Sell && c.FaceValue == 0m)
                .ToList();

            // Market value = FaceValue × latest quoted clean price / 100 (same as GetPortfolioDetail /
            // GetInstrumentDetail). Adding Mtm_Adjustment to BookValue double-counts for FVPL: the Valuation
            // engine already resets FVPL BookValue to fair value, so the day's MTM movement would be added a
            // second time (a 10,000,000 @ 104 position showed market value 10,600,298 instead of 10,400,000).
            // Falls back to BookValue + Mtm only when no price has ever been quoted for the instrument.
            var mtmSecNames = holdingBookings.Select(b => b.SecurityName).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
            var latestPriceMap = (await _repoMtmInstrument.GetAsync(m => mtmSecNames.Contains(m.InstrumentName)))
                .Where(m => !string.IsNullOrEmpty(m.InstrumentName))
                .GroupBy(m => m.InstrumentName)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.RevaluationDate).First().NewPrice ?? 0m);
            decimal MvOf(SecurityBooking b) =>
                !string.IsNullOrEmpty(b.SecurityName) && latestPriceMap.TryGetValue(b.SecurityName, out var qp) && qp > 0
                    ? Math.Round(b.FaceValue * qp / 100m, 12)
                    : Math.Round((b.BookValue != 0m ? b.BookValue : b.Consideration) + b.Mtm_Adjustment_Amount, 12);

            // ── 2. Portfolio category helpers ─────────────────────────────────────
            // Map enum → display label
            static string Label(Portfolio_Type_Category cat) => cat switch
            {
                Portfolio_Type_Category.FVPL => "FVPL",
                Portfolio_Type_Category.FVOCI => "FVOCI",
                Portfolio_Type_Category.Amortized_Cost => "HTM",
                _ => cat.ToString()
            };

            var categories = new[]
            {
                Portfolio_Type_Category.FVPL,
                Portfolio_Type_Category.FVOCI,
                Portfolio_Type_Category.Amortized_Cost
            };

            // ── 3. Bank Position cards ────────────────────────────────────────────
            // Pre-load sub-portfolio counts per category from the SubPortfolio table
            // so newly created sub-portfolios with no trades are correctly counted.
            var allSubPortfolios = (await _repoSubPortfolio.GetAsync(sp => !sp.Deleted)).ToList();
            var subPortCountByCategory = allSubPortfolios
                .GroupBy(sp => sp.PortfolioCategory)
                .ToDictionary(g => g.Key, g => g.Count());

            var bankPosition = categories.Select(cat =>
            {
                var catBookings = holdingBookings
                    .Where(b => b.Portfolio_Type_Category == cat)
                    .ToList();

                // Book value must be the FULL position (settled + pending) so the per-category
                // cards agree with this category's Portfolio Summary row and add up to the
                // Bank Wide total — both of which use SettledBookOf + PendingBookOf (TotalBookOf).
                // Using bare BvOf here undercounts any position that still has unsettled lots.
                var bookValue = catBookings.Sum(TotalBookOf);
                //var bookValue = catBookings.Sum(BvOf);
                var mtmTotal = catBookings.Sum(b => b.Mtm_Adjustment_Amount);
                var accruedInterest = catBookings.Sum(b => b.AccruedInterest);

                return new PortfolioCardData
                {
                    Category = Label(cat),
                    BookValue = Math.Round(bookValue, 12),
                    // Settled positions are marked to market (MvOf); unsettled lots stay at book value.
                    MarketValue = Math.Round(catBookings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(MvOf) + catBookings.Sum(PendingBookOf), 12),
                    UnrealizedPLOrOCI = Math.Round(mtmTotal, 12),
                    AccruedInterest = Math.Round(accruedInterest, 12),
                    SubPortfolioCount = subPortCountByCategory.TryGetValue(cat, out var spCnt) ? spCnt : 0,
                    InstrumentCount = holdingBookings.Where(b => b.Portfolio_Type_Category == cat).Select(b => b.ProductId).Distinct().Count() // SEC-214/291: live holdings only, so a fully-sold instrument isn't counted (a matured one still is)
                };
            }).ToList();

            // ── 4. Bank Wide Data ─────────────────────────────────────────────────
            static decimal BvOf(SecurityBooking b) => b.BookValue != 0 ? b.BookValue : b.Consideration;
            var totalBookValue = holdingBookings.Sum(BvOf);
            var totalMtm = holdingBookings.Sum(b => b.Mtm_Adjustment_Amount);
            var totalFaceValue = holdingBookings.Sum(TotalFaceOf);
            var settledBookValue = holdingBookings.Sum(SettledBookOf);
            var unsettledBookValue = holdingBookings.Sum(PendingBookOf);
            var totalBookOverall = settledBookValue + unsettledBookValue;
            var totalAccruedInt = holdingBookings.Sum(b => b.AccruedInterest);

            // Settled / Unsettled Market Value: pro-rate total MTM by settlement split
            //var settledMtm = totalBookValue > 0 && settledBookValue > 0
            //    ? totalMtm * (settledBookValue / totalBookValue)
            //    : 0m;
            //var unsettledMtm = totalMtm - settledMtm;

            // Only settled positions are marked to market; unsettled lots carry no MTM.
            var settledMtm = totalMtm;
            var unsettledMtm = 0m;

            // Unrealized P&L = FVPL + HTM MTM; Unrealized OCI = FVOCI MTM
            var fvociMtm = holdingBookings
                  .Where(b => b.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI)
                .Sum(b => b.Mtm_Adjustment_Amount);
            var plMtm = totalMtm - fvociMtm;

            // Realized P&L = covered-short realized (closed Sell bookings) + long-sale realized (stored on
            // sell transactions, #5). Long sales never create a closed Sell booking, so without the second
            // term realized read 0 for a book of ordinary long sales.
            var realizedTxByBooking = await RealizedPlByBookingAsync(coreBookings.Select(b => b.Id).ToList());
            var totalRealizedPL = sellBookings
                .Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium))
                + realizedTxByBooking.Values.Sum();

            var unsettledTradesCount = allBookings
                .Count(c => c.SettlementStatus == SettlementStatus.UnSettled
                         && c.BookingTransactionType != BookingTransactionType.ThirdParty
                         && c.BookingTransactionType != BookingTransactionType.SoloTrade
                         && c.BookingTransactionType != BookingTransactionType.Settlement);

            var bankWideData = new BankWideData
            {
                //TotalMarketValue = Math.Round(totalBookValue + totalMtm, 12),
                //TotalBookValue = Math.Round(totalBookValue, 12),
                // Settled positions marked to market (MvOf); unsettled lots at book. Was totalBookOverall +
                // totalMtm, which double-counts FVPL (BookValue already reset to fair value by Valuation).
                TotalMarketValue = Math.Round(holdingBookings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(MvOf) + holdingBookings.Sum(PendingBookOf), 12),
                TotalBookValue = Math.Round(totalBookOverall, 12),
                TotalFaceValue = Math.Round(totalFaceValue, 12),
                WeightedAverageCost = WeightedAverageCostOf(holdingBookings),
                SettledBookValue = Math.Round(settledBookValue, 12),
                UnsettledBookValue = Math.Round(unsettledBookValue, 12),
                SettledMarketValue = Math.Round(settledBookValue + settledMtm, 12),
                UnsettledMarketValue = Math.Round(unsettledBookValue + unsettledMtm, 12),
                UnsettledTradesCount = unsettledTradesCount,
                TotalUnrealizedPL = Math.Round(plMtm, 12),
                TotalUnrealizedOCI = Math.Round(fvociMtm, 12),
                TotalRealizedPL = Math.Round(totalRealizedPL, 12),
                TotalAccruedInterest = Math.Round(totalAccruedInt, 12)
            };

            // ── 5. Holdings Allocation (Interest Bearing vs Discount) ─────────────
            // Scoped to the date filter so the pie chart reflects the selected period.
            var scopedHoldings = dateFilteredBookings
                .Where(b => b.BookingTransactionType != BookingTransactionType.Sell)
                .ToList();
            var ibValue = scopedHoldings
                .Where(b => b.ProductType == ProductType.InterestBearing)
                .Sum(b => b.Position);
            var diValue = scopedHoldings
                .Where(b => b.ProductType == ProductType.NonInterestBearing)
                .Sum(b => b.Position);
            var holdingsTotal = ibValue + diValue;

            var holdingsAllocation = new HoldingsAllocationData
            {
                TotalValue = Math.Round(holdingsTotal, 12),
                InterestBearingValue = Math.Round(ibValue, 12),
                DiscountInstrumentValue = Math.Round(diValue, 12),
                InterestBearingPercentage = holdingsTotal > 0 ? Math.Round(ibValue / holdingsTotal * 100, 2) : 0,
                DiscountInstrumentPercentage = holdingsTotal > 0 ? Math.Round(diValue / holdingsTotal * 100, 2) : 0
            };

            // ── 6. Trading Activity (Purchase vs Sale consideration) ──────────────
            // Scoped to the date filter so the pie chart reflects the selected period.
            var purchaseValue = dateFilteredBookings
                .Where(b => b.BookingTransactionType == BookingTransactionType.Buy)
                .Sum(b => b.Consideration);
            var saleValue = dateFilteredBookings
                .Where(b => b.BookingTransactionType == BookingTransactionType.Sell)
                .Sum(b => b.Consideration);
            var tradingTotal = purchaseValue + saleValue;

            var tradingActivity = new TradingActivityData
            {
                TotalValue = Math.Round(tradingTotal, 12),
                PurchaseValue = Math.Round(purchaseValue, 12),
                SaleValue = Math.Round(saleValue, 12),
                PurchasePercentage = tradingTotal > 0 ? Math.Round(purchaseValue / tradingTotal * 100, 2) : 0,
                SalePercentage = tradingTotal > 0 ? Math.Round(saleValue / tradingTotal * 100, 2) : 0
            };

            // ── 7. Portfolio Summary table ────────────────────────────────────────
            var portfolioSummary = categories.Select(cat =>
            {
                var catHoldings = holdingBookings
                     .Where(b => b.Portfolio_Type_Category == cat)
                     .ToList();
                var catSells = sellBookings
                    .Where(b => b.Portfolio_Type_Category == cat)
                    .ToList();

                var bv = catHoldings.Sum(BvOf);
                var catMtm = catHoldings.Sum(b => b.Mtm_Adjustment_Amount);

                // Derive settled / unsettled splits from SettlementStatus (DB columns always 0)
                //var settledBV = catHoldings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(BvOf);
                //var unsettledBV = catHoldings.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(BvOf);

                // Settled = FaceValue/BookValue columns; Unsettled = UnsettledFaceValue/UnsettledBookValue.
                var settledBV = catHoldings.Sum(SettledBookOf);
                var unsettledBV = catHoldings.Sum(PendingBookOf);
                var totalBV = settledBV + unsettledBV;

                //var settledFV = catHoldings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => b.FaceValue);
                //var unsettledFV = catHoldings.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(b => b.FaceValue);
                //var totalFV = catHoldings.Sum(b => b.FaceValue);
                var settledFV = catHoldings.Sum(SettledFaceOf);
                var unsettledFV = catHoldings.Sum(PendingFaceOf);
                var totalFV = catHoldings.Sum(TotalFaceOf);

                // Market value S/U/T: pro-rate total MTM by book-value split
                //var settledMV = bv > 0 && settledBV > 0
                //    ? settledBV + catMtm * (settledBV / bv)
                //    : settledBV;
                //var unsettledMV = bv > 0 && unsettledBV > 0
                //    ? unsettledBV + catMtm * (unsettledBV / bv)
                //    : unsettledBV;

                // Only settled positions are marked to market; unsettled lots carry no MTM. Market value is
                // FaceValue × latest price / 100 (MvOf), NOT settledBV + catMtm — which double-counts for
                // FVPL (BookValue is already fair value after the Valuation engine reset it).
                var settledMV = catHoldings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(MvOf);
                var unsettledMV = unsettledBV;

                // Weighted average EIR: Σ(BookValue × PortfolioEIR) / ΣBookValue
                var eirNumerator = catHoldings.Sum(b => b.PortfolioEIR * BvOf(b));
                var avgEIR = bv > 0 ? eirNumerator / bv : 0m;

                // Realized P&L from sell bookings for this category
                var catRealizedPL = catSells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium))
                                 + coreBookings.Where(b => b.Portfolio_Type_Category == cat)
                                               .Sum(b => realizedTxByBooking.GetValueOrDefault(b.Id, 0m));

                // HTM realized P&L: not conventionally tracked as "trading" gain/loss → null
                // FVOCI: realized P&L is via OCI recycling — show computed value
                // FVPL: direct P&L on sale
                decimal? realizedPL = cat == Portfolio_Type_Category.Amortized_Cost
                    ? null
                    : Math.Round(catRealizedPL, 12);

                return new PortfolioSummaryRow
                {
                    Portfolio = Label(cat),
                    FaceValue = new SutValue { Settled = Math.Round(settledFV, 12), Unsettled = Math.Round(unsettledFV, 12), Total = Math.Round(totalFV, 12) },
                    //BookValue = new SutValue { Settled = Math.Round(settledBV, 12), Unsettled = Math.Round(unsettledBV, 12), Total = Math.Round(bv, 12) },
                    //MarketValue = new SutValue { Settled = Math.Round(settledMV, 12), Unsettled = Math.Round(unsettledMV, 12), Total = Math.Round(bv + catMtm, 12) },
                    BookValue = new SutValue { Settled = Math.Round(settledBV, 12), Unsettled = Math.Round(unsettledBV, 12), Total = Math.Round(totalBV, 12) },
                    MarketValue = new SutValue { Settled = Math.Round(settledMV, 12), Unsettled = Math.Round(unsettledMV, 12), Total = Math.Round(settledMV + unsettledMV, 12) },
                    UnrealizedPLOrOCI = Math.Round(catMtm, 12),
                    RealizedPL = realizedPL,
                    AccruedInterest = Math.Round(catHoldings.Sum(b => b.AccruedInterest), 12),
                    AvgEIRWeighted = Math.Round(avgEIR * 100m, 12), // ×100: PortfolioEIR fraction → percentage, matching Yield display
                    WeightedAverageCost = WeightedAverageCostOf(catHoldings),
                    SubPortfolioCount = subPortCountByCategory.TryGetValue(cat, out var spCntRow) ? spCntRow : 0,
                    InstrumentCount = holdingBookings.Where(b => b.Portfolio_Type_Category == cat).Select(b => b.ProductId).Distinct().Count() // SEC-214/291: live holdings only, so a fully-sold instrument isn't counted (a matured one still is)
                };
            }).ToList();

            // ── 8. P&L Movement chart + OCI Movement ─────────────────────────────
            // Load MTM records for all holding securities to build the bank-wide P&L chart
            // and compute the FVOCI OCI movement within the filter period.
            var holdingSecNames = holdingBookings.Select(b => b.SecurityName).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
            var fvociSecNames = holdingBookings
                .Where(b => b.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI)
                .Select(b => b.SecurityName)
                .Where(s => !string.IsNullOrEmpty(s))
                .Distinct()
                .ToList();

            List<PLMovementPoint> plMovement = new();
            decimal ociMovement = 0m;

            if (holdingSecNames.Count > 0)
            {
                // Source the P&L-Movement chart and OCI movement from the AUTHORITATIVE per-booking EOD
                // valuation entries (SecurityValuationEodEntry.MovementAmount), NOT the MarkToMarketInstrument
                // records' MtmAdjustmentAmount — that field is an approval-time figure computed against a
                // single arbitrary booking (the largest-|position|, which for a multi-booking instrument
                // could be a short) and is no longer populated. Each valuation entry is one booking valued on
                // one BusinessDate, with the real daily movement the Valuation engine posted.
                var valuationEntries = (await _repoValuationEod.GetAsync(v => holdingSecNames.Contains(v.SecurityName))).ToList();

                // Apply the chart's date filter by BusinessDate.
                if (filter?.Start_Date is not null)
                {
                    var chartStart = DateOnly.FromDateTime(filter.Start_Date.Value);
                    valuationEntries = valuationEntries.Where(v => v.BusinessDate >= chartStart).ToList();
                }
                if (filter?.End_Date is not null)
                {
                    var chartEnd = DateOnly.FromDateTime(filter.End_Date.Value);
                    valuationEntries = valuationEntries.Where(v => v.BusinessDate <= chartEnd).ToList();
                }

                plMovement = valuationEntries
                    .GroupBy(v => v.BusinessDate)
                    .OrderBy(g => g.Key)
                    .Select(g => new PLMovementPoint
                    {
                        Date = g.Key.ToString("dd/MM"),
                        PL = Math.Round(g.Sum(v => v.MovementAmount), 12)
                    })
                    .ToList();

                ociMovement = valuationEntries
                    .Where(v => v.PortfolioCategory == Portfolio_Type_Category.FVOCI)
                    .Sum(v => v.MovementAmount);
            }

            // ── 9. Assemble response ──────────────────────────────────────────────
            var response = new PortfolioOverviewResponse
            {
                AsOfDate = DateTime.UtcNow,
                BankPosition = bankPosition,
                BankWideData = bankWideData,
                HoldingsAllocation = holdingsAllocation,
                TradingActivity = tradingActivity,
                PortfolioSummary = portfolioSummary,
                PLMovementOverTime = plMovement,
                OciMovement = Math.Round(ociMovement, 12)
            };

            return new AppResponse<PortfolioOverviewResponse>(response, "PortfolioOverview");
        }
    }
}
