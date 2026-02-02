using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Text;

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


        //public async Task<PagedResponse<IReadOnlyList<IBISecurity>>> GetAllIBISecurities(GetSecurityBookingFilters filter, AppUser user)
        //{
        //    // Step 1: Fetch all SecurityBooking entries as IQueryable
        //    var bookings = await _repo.GetAllQueryable(null, null, null);
        //    bookings = bookings.OrderByDescending(c => c.Updated_At).AsQueryable();

        //    // Step 2: Apply Search Filters
        //    var matchingProductIds = new List<Guid>();
        //    if (!string.IsNullOrEmpty(filter.Search))
        //    {
        //        var search = filter.Search.ToLower();
        //        var isExactMatch = filter.FilterParam == 0;

        //        // Pre-fetch products that match search criteria on InstrumentName/ProductName
        //        var allInterestBearingProducts = await _repoProduct.GetAsync(p =>
        //            p.ProductType == ProductType.InterestBearing);

        //        if (filter.Status_In is not null)
        //        {
        //            allInterestBearingProducts = allInterestBearingProducts
        //                .Where(p => filter.Status_In.Contains(p.State))
        //                .ToList();
        //        }

        //        matchingProductIds = allInterestBearingProducts
        //            .Where(p =>
        //                (!string.IsNullOrEmpty(p.InstrumentName) &&
        //                 (isExactMatch ? p.InstrumentName.ToLower() == search : p.InstrumentName.ToLower().Contains(search))) ||
        //                (!string.IsNullOrEmpty(p.ProductName) &&
        //                 (isExactMatch ? p.ProductName.ToLower() == search : p.ProductName.ToLower().Contains(search))))
        //            .Select(p => p.Id)
        //            .ToList();

        //        // Apply search on booking fields OR product fields
        //        if (filter.FilterParam == 0)
        //        {
        //            bookings = bookings.Where(c => 
        //                c.SecurityCode.ToLower() == search ||
        //                (matchingProductIds.Any() && matchingProductIds.Contains(c.ProductId)));
        //        }
        //        else if (filter.FilterParam == 1)
        //        {
        //            bookings = bookings.Where(c => 
        //                c.SecurityName.ToLower().Contains(search) ||
        //                (matchingProductIds.Any() && matchingProductIds.Contains(c.ProductId)));
        //        }
        //        else
        //        {
        //            bookings = bookings.Where(c => 
        //                c.SecurityCode.ToLower() == search ||
        //                c.SecurityName.ToLower().Contains(search) ||
        //                (matchingProductIds.Any() && matchingProductIds.Contains(c.ProductId)));
        //        }
        //    }

        //    // Step 3: Apply Ownership Filter
        //    bookings = GenericFilters<SecurityBooking>.ApplyOwnerFilter(filter.Filter_by, user, bookings);

        //    // Step 4: Apply Date Range Filter
        //    if (filter.Start_Date is not null)
        //        bookings = bookings.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

        //    if (filter.End_Date is not null)
        //        bookings = bookings.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

        //    // Step 5: Filter by ProductType (if specified)
        //    if (filter.ProductType is not null)
        //        bookings = bookings.Where(c => c.ProductType == filter.ProductType.Value);


        //    if (filter.Portfolio_Category_In is not null && filter.Portfolio_Category_In.Length > 0)
        //    {
        //        bookings = bookings.Where(c =>
        //            filter.Portfolio_Category_In.Contains(c.Portfolio_Type_Category));
        //    }

        //    // Step 5.5: Filter for InterestBearing products with Buy/Sell transactions only
        //    bookings = bookings.Where(b =>
        //        b.BookingTransactionType == BookingTransactionType.Buy ||
        //        b.BookingTransactionType == BookingTransactionType.Sell);
        //    var h = bookings.ToList();

        //    // Step 6: Materialize list of productIds
        //    var productIds = bookings.Select(x => x.ProductId).Distinct().ToList();
        //    var k = productIds.ToList();

        //    var productsList = new List<Product>();

        //    if (filter.Status_In is not null)
        //    {
        //      productsList = await _repoProduct.GetAsync(p =>
        //      productIds.Contains(p.Id) && p.ProductType == ProductType.InterestBearing &&
        //      filter.Status_In.Contains(p.State));
        //    }

        //    else
        //    {
        //      productsList = await _repoProduct.GetAsync(p =>
        //      productIds.Contains(p.Id) && p.ProductType == ProductType.InterestBearing);
        //    }

        //    // Step 7: Fetch corresponding interest-bearing Products
        //    //var productsList = await _repoProduct.GetAsync(p =>
        //    //    productIds.Contains(p.Id) && p.ProductType == ProductType.InterestBearing &&
        //    //    p.State == ProductState.Active); // ✅ Only Active products

        //    var products = productsList.ToDictionary(p => p.Id, p => p);

        //    // Step 7.5: Fetch SubPortfolio names
        //    var subPortfolioIds = bookings
        //        .Where(b => b.SubPortfolioId.HasValue)
        //        .Select(b => b.SubPortfolioId.Value)
        //        .Distinct()
        //        .ToList();

        //    var subPortfolios = new Dictionary<Guid, string>();
        //    if (subPortfolioIds.Any())
        //    {
        //        var subPortfolioList = await _repoSubPortfolio.GetAsync(sp => subPortfolioIds.Contains(sp.Id));
        //        subPortfolios = subPortfolioList.ToDictionary(sp => sp.Id, sp => sp.SubPortfolioName);
        //    }

        //    var now = DateOnly.FromDateTime(DateTime.UtcNow);

        //    // Step 8: Filter bookings that match available products
        //    var bookingList = bookings
        //        .AsEnumerable() // ✅ Switch to LINQ to Objects (in-memory)
        //        .Where(b => products.ContainsKey(b.ProductId));
        //    //.ToList(); // ✅ Materialize the query into memory

        //    //var settledBookValue = bookingList
        //    //    .Where(x => x.SettlementStatus == SettlementStatus.Settled)
        //    //    .Sum(x => x.FaceValue);

        //    //var unsettledBookValue = bookingList
        //    //    .Where(x => x.SettlementStatus == SettlementStatus.UnSettled)
        //    //    .Sum(x => x.FaceValue);

        //    //var totalBookValue = settledBookValue + unsettledBookValue;

        //    //var bookValuesByProduct = bookingList
        //    //                              .GroupBy(b => new { b.ProductId, b.SubPortfolioId })
        //    //                            .ToDictionary(
        //    //                                g => g.Key,
        //    //                                g => new
        //    //                                {
        //    //                                    SettledValue = g
        //    //                                        .Where(x => x.SettlementStatus == SettlementStatus.Settled)
        //    //                                        .Sum(x => x.FaceValue),

        //    //                                    UnsettledValue = g
        //    //                                        .Where(x => x.SettlementStatus == SettlementStatus.UnSettled)
        //    //                                        .Sum(x => x.FaceValue)
        //    //                                }
        //    //                            );



        //    //var result = bookingList
        //    //       .Select(b =>
        //    //       {
        //    //           var product = products[b.ProductId];

        //    //           var key = new { b.ProductId, b.SubPortfolioId };

        //    //           var bookValues = bookValuesByProduct[key];

        //    //           return new IBISecurity
        //    //           {
        //    //               InstrumentName = product.InstrumentName,
        //    //               MaturityDate = product.MaturityDate,
        //    //               BookValue = b.Consideration,
        //    //               FaceValue = b.FaceValue,
        //    //               DirtyPrice = b.DirtyPrice,
        //    //               CouponRate = product.CouponRate,
        //    //               WeightedAveragePrice = b.Price,
        //    //               Status = product.State.ToString(),
        //    //               LastDate = DateOnly.FromDateTime(b.Updated_At),
        //    //               SubPortfolioCategory = b.Portfolio_Type_Sub_Category,
        //    //               PortfolioCategory = b.Portfolio_Type_Category,
        //    //               SubPortfolioId = b.SubPortfolioId?.ToString(),
        //    //               SubPortfolioName = b.SubPortfolioId.HasValue && subPortfolios.ContainsKey(b.SubPortfolioId.Value) 
        //    //                   ? subPortfolios[b.SubPortfolioId.Value] 
        //    //                   : null,

        //    //               // ✅ PER PRODUCT VALUES
        //    //               SettledBookValue = bookValues.SettledValue,
        //    //               UnsettledBookValue = bookValues.UnsettledValue,
        //    //               TotalBookValue = bookValues.SettledValue + bookValues.UnsettledValue
        //    //           };
        //    //       })
        //    //       .ToList();

        //    var grouped = bookingList
        //                        .GroupBy(b => new { b.ProductId, b.SubPortfolioId })
        //                        .ToList();


        //    // Step 9: Project to IBISecurity
        //    var result = grouped.Select(g =>
        //    {
        //        var sample = g.First(); // representative booking
        //        var product = products[sample.ProductId];

        //        var settled = g
        //            .Where(x => x.SettlementStatus == SettlementStatus.Settled)
        //            .Sum(x => x.FaceValue);

        //        var unsettled = g
        //            .Where(x => x.SettlementStatus == SettlementStatus.UnSettled)
        //            .Sum(x => x.FaceValue);

        //        return new IBISecurity
        //        {
        //            InstrumentName = product.InstrumentName,
        //            MaturityDate = product.MaturityDate,
        //            ProductName = product.ProductName,

        //            // portfolio position
        //            FaceValue = g.Sum(x => x.FaceValue),
        //            BookValue = g.Sum(x => x.Consideration),

        //            DirtyPrice = sample.DirtyPrice,
        //            CouponRate = product.CouponRate,
        //            //WeightedAveragePrice = sample.Price,
        //            //WeightedAveragePrice = sample.WeightedAverage,
        //            WeightedAveragePrice = (sample.BookValue / sample.FaceValue) * 100,

        //            Status = product.State.ToString(),
        //            LastDate = DateOnly.FromDateTime(sample.Updated_At),

        //            PortfolioCategory = sample.Portfolio_Type_Category,
        //            SubPortfolioCategory = sample.Portfolio_Type_Sub_Category,
        //            SubPortfolioId = sample.SubPortfolioId?.ToString(),

        //            SubPortfolioName =
        //                sample.SubPortfolioId.HasValue &&
        //                subPortfolios.ContainsKey(sample.SubPortfolioId.Value)
        //                    ? subPortfolios[sample.SubPortfolioId.Value]
        //                    : null,

        //            // ✅ grouped values
        //            //SettledBookValue = settled,
        //            SettledBookValue = sample.BookValue,
        //            UnsettledBookValue = unsettled,
        //            TotalBookValue = settled + unsettled
        //        };
        //    })
        //        .ToList();

        //    // Step 10: Apply Pagination
        //    var count = result.Count;
        //    var pagedResult = result
        //        .Skip((filter.Page - 1) * filter.Page_Size)
        //        .Take(filter.Page_Size)
        //        .ToList();

        //    // Step 11: Generate CSV content if requested
        //    string csv = null;
        //    string downloadUrl = null;
        //    if (filter.DownloadAsCsv)
        //    {
        //        csv = CsvExporter.ToCsv(result); // Use full result for CSV, not paged

        //        var fileName = $"IBISecurities_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
        //        var filePath = Path.Combine(_env.WebRootPath, "downloads", fileName);

        //        // Ensure the directory exists
        //        Directory.CreateDirectory(Path.GetDirectoryName(filePath));

        //        await File.WriteAllTextAsync(filePath, csv);

        //        // Set the download URL
        //        var baseUrl = _httpContextAccessor.HttpContext?.Request?.Host.Value;
        //        var scheme = _httpContextAccessor.HttpContext?.Request?.Scheme;
        //        downloadUrl = $"{scheme}://{baseUrl}/downloads/{fileName}";
        //    }

        //    // Step 12: Return combined response
        //    var response = new SecurityBookingResult
        //    {
        //        Records = pagedResult,
        //        TotalCount = count,
        //        Page = filter.Page,
        //        PageSize = filter.Page_Size,
        //        CsvContent = csv
        //    };

        //    // Step 11: Return response with optional CSV
        //    return new PagedResponse<IReadOnlyList<IBISecurity>>(
        //        "Success",
        //        pagedResult,
        //        count,
        //        filter.Page,
        //        filter.Page_Size,
        //        csv, // this will be null unless flag is set,
        //        downloadUrl
        //    );
        //}

        //public async Task<PagedResponse<IReadOnlyList<IBISecurity>>> GetAllIBISecurities(GetSecurityBookingFilters filter, AppUser user)
        //{
        //    // Step 1: Build base query with filters applied at database level
        //    var bookingsQuery = await _repo.GetAllQueryable(null, null, null);

        //    // Step 2: Filter for InterestBearing products with Buy/Sell transactions only
        //    bookingsQuery = bookingsQuery.Where(b =>
        //        b.BookingTransactionType == BookingTransactionType.Buy ||
        //        b.BookingTransactionType == BookingTransactionType.Sell);

        //    // Step 3: Apply Ownership Filter
        //    bookingsQuery = GenericFilters<SecurityBooking>.ApplyOwnerFilter(filter.Filter_by, user, bookingsQuery);

        //    // Step 4: Apply Date Range Filters
        //    if (filter.Start_Date is not null)
        //        bookingsQuery = bookingsQuery.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

        //    if (filter.End_Date is not null)
        //        bookingsQuery = bookingsQuery.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

        //    // Step 5: Apply ProductType Filter
        //    if (filter.ProductType is not null)
        //        bookingsQuery = bookingsQuery.Where(c => c.ProductType == filter.ProductType.Value);

        //    // Step 6: Apply Portfolio Category Filter
        //    if (filter.Portfolio_Category_In is not null && filter.Portfolio_Category_In.Length > 0)
        //    {
        //        bookingsQuery = bookingsQuery.Where(c =>
        //            filter.Portfolio_Category_In.Contains(c.Portfolio_Type_Category));
        //    }

        //    // Step 7: Apply Search Filters
        //    if (!string.IsNullOrEmpty(filter.Search))
        //    {
        //        var search = filter.Search.ToLower();
        //        var isExactMatch = filter.FilterParam == 0;

        //        if (filter.FilterParam == 0) // Exact match on SecurityCode
        //        {
        //            bookingsQuery = bookingsQuery.Where(c => c.SecurityCode.ToLower() == search);
        //        }
        //        else if (filter.FilterParam == 1) // Contains on SecurityName
        //        {
        //            bookingsQuery = bookingsQuery.Where(c => c.SecurityName.ToLower().Contains(search));
        //        }
        //        else // Both SecurityCode and SecurityName
        //        {
        //            bookingsQuery = bookingsQuery.Where(c =>
        //                c.SecurityCode.ToLower() == search ||
        //                c.SecurityName.ToLower().Contains(search));
        //        }
        //    }

        //    // Step 8: Get distinct ProductIds for efficient product lookup
        //    var productIds = await bookingsQuery
        //        .Select(x => x.ProductId)
        //        .Distinct()
        //        .ToListAsync();

        //    if (!productIds.Any())
        //    {
        //        return new PagedResponse<IReadOnlyList<IBISecurity>>(
        //            "Success",
        //            new List<IBISecurity>(),
        //            0,
        //            filter.Page,
        //            filter.Page_Size,
        //            null,
        //            null
        //        );
        //    }

        //    // Step 9: Fetch products in a single query with status filter
        //    List<Product> productsList;

        //    if (filter.Status_In is not null && filter.Status_In.Any())
        //    {
        //        productsList = await _repoProduct.GetAsync(p =>
        //            productIds.Contains(p.Id) &&
        //            p.ProductType == ProductType.InterestBearing &&
        //            filter.Status_In.Contains(p.State));
        //    }
        //    else
        //    {
        //        productsList = await _repoProduct.GetAsync(p =>
        //            productIds.Contains(p.Id) &&
        //            p.ProductType == ProductType.InterestBearing);
        //    }

        //    var products = productsList.ToDictionary(p => p.Id, p => p);

        //    // Step 10: Apply product name/instrument name search if needed
        //    if (!string.IsNullOrEmpty(filter.Search))
        //    {
        //        var search = filter.Search.ToLower();
        //        var isExactMatch = filter.FilterParam == 0;

        //        var matchingProductIds = products.Values
        //            .Where(p =>
        //                (!string.IsNullOrEmpty(p.InstrumentName) &&
        //                 (isExactMatch ? p.InstrumentName.ToLower() == search : p.InstrumentName.ToLower().Contains(search))) ||
        //                (!string.IsNullOrEmpty(p.ProductName) &&
        //                 (isExactMatch ? p.ProductName.ToLower() == search : p.ProductName.ToLower().Contains(search))))
        //            .Select(p => p.Id)
        //            .ToHashSet();

        //        if (matchingProductIds.Any())
        //        {
        //            // Include bookings that match product search criteria
        //            bookingsQuery = bookingsQuery.Where(b => matchingProductIds.Contains(b.ProductId));
        //        }
        //    }

        //    // Step 11: Filter bookings to only include those with valid products
        //    var validProductIds = products.Keys.ToHashSet();
        //    bookingsQuery = bookingsQuery.Where(b => validProductIds.Contains(b.ProductId));

        //    // Step 12: Order by Updated_At
        //    bookingsQuery = bookingsQuery.OrderByDescending(c => c.Updated_At);

        //    // Step 13: Materialize bookings into memory for grouping
        //    var bookingList = await bookingsQuery.ToListAsync();

        //    if (!bookingList.Any())
        //    {
        //        return new PagedResponse<IReadOnlyList<IBISecurity>>(
        //            "Success",
        //            new List<IBISecurity>(),
        //            0,
        //            filter.Page,
        //            filter.Page_Size,
        //            null,
        //            null
        //        );
        //    }

        //    // Step 14: Fetch SubPortfolio names
        //    var subPortfolioIds = bookingList
        //        .Where(b => b.SubPortfolioId.HasValue)
        //        .Select(b => b.SubPortfolioId.Value)
        //        .Distinct()
        //        .ToList();

        //    var subPortfolios = new Dictionary<Guid, string>();
        //    if (subPortfolioIds.Any())
        //    {
        //        var subPortfolioList = await _repoSubPortfolio.GetAsync(sp => subPortfolioIds.Contains(sp.Id));
        //        subPortfolios = subPortfolioList.ToDictionary(sp => sp.Id, sp => sp.SubPortfolioName);
        //    }

        //    // Step 15: Group by ProductId and SubPortfolioId, then project to IBISecurity
        //    var grouped = bookingList
        //        .GroupBy(b => new { b.ProductId, b.SubPortfolioId })
        //        .Select(g =>
        //        {
        //            var sample = g.OrderByDescending(x => x.Updated_At).First();
        //            var product = products[sample.ProductId];

        //            var totalFaceValue = g.Sum(x => x.FaceValue);
        //            var totalConsideration = g.Sum(x => x.Consideration);

        //            // SettlementStatus: 0 = Settled, 1 = Unsettled
        //            // Use BookValue property for both settled and unsettled
        //            var settledBookValue = g
        //                .Where(x => x.SettlementStatus == SettlementStatus.Settled)
        //                .Sum(x => x.BookValue);

        //            var unsettledBookValue = g
        //                .Where(x => x.SettlementStatus == SettlementStatus.UnSettled)
        //                .Sum(x => x.BookValue);

        //            // Calculate weighted average price using sample's values
        //            var weightedAveragePrice = sample.FaceValue != 0
        //                ? (sample.BookValue / sample.FaceValue) * 100
        //                : 0;

        //            return new IBISecurity
        //            {
        //                InstrumentName = product.InstrumentName,
        //                ProductName = product.ProductName,
        //                MaturityDate = product.MaturityDate,

        //                // Grouped position values
        //                FaceValue = totalFaceValue,
        //                BookValue = totalConsideration,

        //                DirtyPrice = sample.DirtyPrice,
        //                CouponRate = product.CouponRate,
        //                WeightedAveragePrice = weightedAveragePrice,

        //                Status = product.State.ToString(),
        //                LastDate = DateOnly.FromDateTime(sample.Updated_At),

        //                PortfolioCategory = sample.Portfolio_Type_Category,
        //                SubPortfolioCategory = sample.Portfolio_Type_Sub_Category,
        //                SubPortfolioId = sample.SubPortfolioId?.ToString(),
        //                SubPortfolioName = sample.SubPortfolioId.HasValue && subPortfolios.ContainsKey(sample.SubPortfolioId.Value)
        //                    ? subPortfolios[sample.SubPortfolioId.Value]
        //                    : null,

        //                // Settlement values
        //                SettledBookValue = settledBookValue,
        //                UnsettledBookValue = unsettledBookValue,
        //                TotalBookValue = settledBookValue + unsettledBookValue
        //            };
        //        })
        //        .ToList();

        //    // Step 16: Apply Pagination
        //    var totalCount = grouped.Count;
        //    var pagedResult = grouped
        //        .Skip((filter.Page - 1) * filter.Page_Size)
        //        .Take(filter.Page_Size)
        //        .ToList();

        //    // Step 17: Generate CSV if requested (use full result, not paged)
        //    string csv = null;
        //    string downloadUrl = null;

        //    if (filter.DownloadAsCsv)
        //    {
        //        csv = CsvExporter.ToCsv(grouped);

        //        var fileName = $"IBISecurities_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
        //        var filePath = Path.Combine(_env.WebRootPath, "downloads", fileName);

        //        Directory.CreateDirectory(Path.GetDirectoryName(filePath));
        //        await File.WriteAllTextAsync(filePath, csv);

        //        var baseUrl = _httpContextAccessor.HttpContext?.Request?.Host.Value;
        //        var scheme = _httpContextAccessor.HttpContext?.Request?.Scheme;
        //        downloadUrl = $"{scheme}://{baseUrl}/downloads/{fileName}";
        //    }

        //    // Step 18: Return response
        //    return new PagedResponse<IReadOnlyList<IBISecurity>>(
        //        "Success",
        //        pagedResult,
        //        totalCount,
        //        filter.Page,
        //        filter.Page_Size,
        //        csv,
        //        downloadUrl
        //    );
        //}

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
                    var totalFaceValue = g.Sum(x => x.FaceValue);

                    // CORRECTED: Use BookValue property, not Consideration
                    // BookValue = FaceValue + Premium - Discount (per Dome Doc)
                    // If BookValue is not populated, fall back to calculation:
                    // BookValue = FaceValue + Discount_Premium (where Discount_Premium is positive for premium, negative for discount)
                    var totalBookValue = g.Sum(x => x.BookValue != 0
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

                    // ============================================================
                    // CORRECTED: WeightedAveragePrice calculation per Dome Doc
                    // Formula: Weighted Average = (Total Book Value / Total Face Value) * 100
                    // This should use the GROUPED totals, not just the sample
                    // ============================================================
                    var weightedAveragePrice = totalFaceValue != 0
                        ? (totalBookValue / totalFaceValue) * 100
                        : 0;

                    return new IBISecurity
                    {
                        InstrumentName = product.InstrumentName,
                        ProductName = product.ProductName,
                        MaturityDate = product.MaturityDate,

                        // CORRECTED: Use grouped totals
                        FaceValue = totalFaceValue,
                        BookValue = totalBookValue, // Was: totalConsideration (WRONG)

                        DirtyPrice = sample.DirtyPrice,
                        CouponRate = product.CouponRate,
                        WeightedAveragePrice = weightedAveragePrice, // CORRECTED: Uses grouped totals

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

            // Step 18: Return response
            return new PagedResponse<IReadOnlyList<IBISecurity>>(
                "Success",
                pagedResult,
                totalCount,
                filter.Page,
                filter.Page_Size,
                csv,
                downloadUrl
            );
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
                        WeightedAverageDiscountRate = Math.Round(weightedDiscountRate, 2),
                        WeightedAverageYield = Math.Round(bookValue / faceValue * 100, 2),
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

            var analytics = new Dictionary<string, object>();
            analytics.Add("All Securities", new { TotalValue = totalSecurityValue });

            analytics.Add("Settled Book Value", new { Value = settledBookValue });
            analytics.Add("Unsettled Book Value", new { Value = unSettledBookValue });
            analytics.Add("Total Booked Value", new { TotalValue = totalSecurityValue });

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

    }
}
