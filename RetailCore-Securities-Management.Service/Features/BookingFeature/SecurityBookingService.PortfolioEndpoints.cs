using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Util;
using Securities.Functions.Features.Bonds;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingService
    {
        // ─── Shared helpers ───────────────────────────────────────────────────

        /// <summary>Maps display string to Portfolio_Type_Category enum.</summary>
        private static Portfolio_Type_Category ParseCategory(string category) => category?.ToUpper() switch
        {
            "FVOCI" => Portfolio_Type_Category.FVOCI,
            "HTM" => Portfolio_Type_Category.Amortized_Cost,
            _ => Portfolio_Type_Category.FVPL   // default FVPL
        };

        private static string CategoryLabel(Portfolio_Type_Category cat) => cat switch
        {
            Portfolio_Type_Category.FVOCI => "FVOCI",
            Portfolio_Type_Category.Amortized_Cost => "HTM",
            _ => "FVPL"
        };

        private static string UnrealizedLabel(Portfolio_Type_Category cat) =>
            cat == Portfolio_Type_Category.FVOCI ? "Unrealized OCI" : "Unrealized P&L";

        private static string MaturityBucket(int days)
        {
            if (days <= 7) return "0-7d";
            if (days <= 30) return "8-30d";
            if (days <= 90) return "31-90d";
            if (days <= 180) return "91-180d";
            if (days <= 365) return "181-365d";
            if (days <= 1095) return "1-3y";
            return "3y+";
        }

        // Calendar-accurate remaining tenor between two dates (leap-year aware): counts whole years with
        // AddYears rather than days/365, which drifts by a day per leap year in the span (an exact 2-year
        // bond crossing a leap year used to render "2 Years 1 Days"). Both inputs are date-only (midnight).
        internal static string FormatTenor(DateTime today, DateTime maturity)
        {
            if (maturity <= today) return "Matured";

            int years = 0;
            var cursor = today;
            while (cursor.AddYears(1) <= maturity) { cursor = cursor.AddYears(1); years++; }
            int days = (maturity - cursor).Days;

            static string Yr(int y) => $"{y} Year{(y == 1 ? "" : "s")}";
            static string Dy(int d) => $"{d} Day{(d == 1 ? "" : "s")}";

            if (years == 0) return Dy(days);
            return days == 0 ? Yr(years) : $"{Yr(years)} {Dy(days)}";
        }

        // Remaining tenor from today (UTC) to a maturity date — the instrument/overview maturity countdown.
        internal static string FormatTenor(DateOnly maturity) =>
            FormatTenor(DateTime.UtcNow.Date, maturity.ToDateTime(TimeOnly.MinValue));

        private static string CountBasisDescription(CountBasis cb) => cb switch
        {
            CountBasis.Actual_Actual => "Actual/Actual",
            CountBasis.Actual_365 => "Actual/365",
            CountBasis.Thirty_360 => "30/360",
            CountBasis.Actual_360 => "Actual/360",
            _ => cb.ToString()
        };

        private static string CouponFrequencyLabel(SecurityPurchaseIntervals? freq) => freq switch
        {
            SecurityPurchaseIntervals.Monthly => "Monthly",
            SecurityPurchaseIntervals.Quaterly => "Quarterly",
            SecurityPurchaseIntervals.SemiAnnually => "Semi-Annually",
            SecurityPurchaseIntervals.Annually => "Annually",
            _ => freq?.ToString() ?? "N/A"
        };

        // Realized P&L recorded on the SELL transactions of these bookings, keyed by SecurityBookingId. This
        // captures LONG-sale realized P&L (SecurityTransaction.RealizedPL, set by the sell accounting), which
        // the "closed Sell booking" read path never captured (a long sale doesn't create such a booking).
        // Callers ADD this to the covered-short realized. Robust to a null repo/Task (unit-test mocks): a null
        // task or null result yields an empty map, so the query can never NRE the endpoint.
        private async Task<Dictionary<Guid, decimal>> RealizedPlByBookingAsync(IReadOnlyCollection<Guid> bookingIds)
        {
            // Guard the repo itself: some unit-test harnesses construct the service with a null transaction
            // repo (they don't exercise realized-from-txns), so calling GetAsync would NRE the endpoint.
            if (_repoSecurityTransaction == null || bookingIds == null || bookingIds.Count == 0)
                return new Dictionary<Guid, decimal>();


            var task = _repoSecurityTransaction.GetAsync(t =>
                bookingIds.Contains(t.SecurityBookingId) && t.RealizedPL != 0m);
            var txns = task == null
                ? Enumerable.Empty<SecurityTransaction>()
                : ((await task) ?? Enumerable.Empty<SecurityTransaction>());

            return txns
                .GroupBy(t => t.SecurityBookingId)
                .ToDictionary(g => g.Key, g => g.Sum(t => t.RealizedPL));
        }

        //// Realized P&L for a set of holdings, summed from their SELL transactions (the actual sales) rather
        //// than from booking rows. A sale reduces the booking's face/consideration but never retypes it to
        //// Sell, so the old "closed Sell booking (FaceValue==0)" set was always empty and realized P&L read 0.
        //// This mirrors the per-trade Realized P&L on the Trades tab (proceeds − (|face| + premium/discount)),
        //// so the portfolio total is exactly the sum of those per-trade figures. Split children are excluded
        //// (TransactionSplitType == None) so a sale-into-short is counted once via its parent sell. Keyed by
        //// SecurityBookingId so callers can roll up per sub-portfolio / per instrument.
        //private async Task<Dictionary<Guid, decimal>> RealizedPlByBookingAsync(
        //    IReadOnlyCollection<Guid> bookingIds, DateOnly? start, DateOnly? end)
        //{
        //    if (bookingIds.Count == 0) return new Dictionary<Guid, decimal>();

        //    var sells = (await _repoSecurityTransaction.GetAsync(t =>
        //            bookingIds.Contains(t.SecurityBookingId)
        //            && t.TransactionSplitType == SplitType.None
        //            && (t.BookingTransactionType == BookingTransactionType.Sell
        //               || t.TradeDirection == TradeDirection.Sell))) ?? new List<SecurityTransaction>().ToList();


        //    if (start.HasValue) sells = sells.Where(t => t.ValueDate >= start.Value).ToList();
        //    if (end.HasValue) sells = sells.Where(t => t.ValueDate <= end.Value).ToList();

        //    return sells
        //        .GroupBy(t => t.SecurityBookingId)
        //        .ToDictionary(g => g.Key,
        //                      g => g.Sum(t => t.Consideration - (Math.Abs(t.FaceValue) + t.Discount_Premium)));
        //}

        /// <summary>
        /// Effective book value for a holding.
        /// BookValue is updated by the EIR engine; fall back to Consideration if not yet set.
        /// SettledBookValue / UnsettledBookValue DB columns are never written by the booking
        /// pipeline and are always 0 — never use them for BV calculations.
        /// </summary>
        private static decimal BvOf(SecurityBooking b) =>
            b.BookValue != 0 ? b.BookValue : b.Consideration;

        /// <summary>
        /// Weighted-average clean price of a SINGLE position (per 100 face). Both long and short read the
        /// maintained booking.WeightedAverage field directly rather than recomputing from BookValue:
        /// • Long (FaceValue &gt; 0): cost-basis clean price, set at trade/settlement time from
        ///   FaceValue+Premium-Discount (PortFolioBalancing.CalculateWeightedAveragePrice /
        ///   SettlementProcessor.RecalculateHoldingState) and deliberately left untouched by Mark-to-Market.
        ///   Recomputing live from BookValue was WRONG for FVPL: MTM overwrites BookValue to fair value, so
        ///   the "weighted average" silently drifted to the market price after every MTM run instead of
        ///   staying at cost.
        /// • Short (FaceValue &lt; 0): the maintained weighted-average SALE price; per the FVPL PRD the "no
        ///   weighted average for shorts" rule was cancelled, so a short reports the (face-weighted) clean
        ///   price it was sold short at.
        /// • Flat (FaceValue == 0): 0.
        /// Used for per-instrument / per-trade displays.
        /// </summary>
        private static decimal WaPriceOf(SecurityBooking b) =>
            b.FaceValue != 0m ? Math.Round(b.WeightedAverage, 12) // 12 dp per SEC-274 (was unrounded → 14 dp)
          : 0m;

        /// <summary>
        /// Weighted-average clean price for a SINGLE POSITION's booking row(s) — the group form of
        /// <see cref="WaPriceOf(SecurityBooking)"/>, used where a position may be represented by more than
        /// one row (e.g. an instrument-level group). Unlike <see cref="WeightedAverageCostOf"/>, this does
        /// NOT drop shorts: it prefers the face-weighted long price when long face exists (matching
        /// WeightedAverageCostOf for the common case), but falls back to the face-weighted SHORT sale price
        /// when the position is net short, so a single short holding reports the same non-zero WA here as
        /// it does per-booking via WaPriceOf(SecurityBooking) — instead of silently showing 0. Use this for
        /// a single-instrument display; use WeightedAverageCostOf when deliberately blending cost across
        /// multiple different instruments into one long-only aggregate.
        /// </summary>
        private static decimal WaPriceOf(IEnumerable<SecurityBooking> holdings)
        {
            var list = holdings.Where(b => b.FaceValue != 0m).ToList();

            var longFace = list.Where(b => b.FaceValue > 0m).Sum(b => b.FaceValue);
            if (longFace > 0m)
                return Math.Round(list.Where(b => b.FaceValue > 0m).Sum(b => b.WeightedAverage * b.FaceValue) / longFace, 12);

            var shortFace = list.Where(b => b.FaceValue < 0m).Sum(b => -b.FaceValue);
            return shortFace > 0m
                ? Math.Round(list.Where(b => b.FaceValue < 0m).Sum(b => b.WeightedAverage * -b.FaceValue) / shortFace, 12)
                : 0m;
        }

        /// <summary>
        /// AGGREGATE weighted-average cost (clean price per 100 face) over a set of holdings:
        /// Σ(WeightedAverage_i × FaceValue_i) / Σ(FaceValue_i), restricted to long positions (FaceValue &gt; 0).
        /// Each booking's own maintained WeightedAverage (cost basis, MTM-immune — see WaPriceOf) is used
        /// instead of its live BookValue, so the aggregate stays correct after MTM has fair-valued FVPL
        /// holdings. Shorts are deliberately excluded from the AGGREGATE cost figure (a book's average COST
        /// is a long-side metric; a short's sale-price WA is surfaced per-position via
        /// <see cref="WaPriceOf"/>, not blended into the portfolio cost). Returns 0 when there is no long
        /// face. Rounded to 12 dp.
        /// </summary>
        private static decimal WeightedAverageCostOf(IEnumerable<SecurityBooking> holdings)
        {
            var longs = holdings.Where(b => b.FaceValue > 0m);
            var face = longs.Sum(b => b.FaceValue);
            return face > 0m ? Math.Round(longs.Sum(b => b.WeightedAverage * b.FaceValue) / face, 12) : 0m;
        }

        // ── Settled / pending / total face value ──────────────────────────────────
        // A consolidated position keeps its SETTLED quantity in FaceValue and its PENDING (unsettled)
        // quantity in UnsettledFaceValue — so a face display MUST combine both, else additional future
        // lots (which only grow UnsettledFaceValue) vanish from the position's face. These helpers give
        // one consistent split everywhere and also cover the still-fragmented discount path (a wholly
        // unsettled booking with UnsettledFaceValue == 0 whose whole FaceValue is pending).

        /// <summary>Settled face value: FaceValue holds the settled quantity (0 for a pending-only booking).</summary>
        private static decimal SettledFaceOf(SecurityBooking b) =>
            b.SettlementStatus == SettlementStatus.Settled ? b.FaceValue : 0m;

        /// <summary>Pending (unsettled) face value: the UnsettledFaceValue column, or a wholly-unsettled
        /// booking's FaceValue when the column is not populated (fragmented discount path).</summary>
        private static decimal PendingFaceOf(SecurityBooking b) =>
            b.UnsettledFaceValue > 0m
                ? b.UnsettledFaceValue
                : (b.SettlementStatus == SettlementStatus.UnSettled ? b.FaceValue : 0m);

        /// <summary>Total position face value = settled + pending.</summary>
        //private static decimal TotalFaceOf(SecurityBooking b) => SettledFaceOf(b) + PendingFaceOf(b);
        // internal: also used by SubPortfolioService so the sub-portfolio list shows the same face value.
        internal static decimal TotalFaceOf(SecurityBooking b) => SettledFaceOf(b) + PendingFaceOf(b);

        // ── Customer's side of a trade (customer sub-account views) ───────────────
        // A CASA customer trade stores the TREASURY's side on BookingTransactionType / TradeDirection
        // (an FE Buy is the treasury buying FROM the customer), and the customer's own side on
        // CustomerTransactionType — use that for CASA trades. Every other trade keeps the existing rule.
        private static bool IsCustomerBuy(SecurityTransaction t) =>
            t.IsCasaCustomerTrade && t.CustomerTransactionType.HasValue
                ? t.CustomerTransactionType == BookingTransactionType.Buy
                : t.BookingTransactionType == BookingTransactionType.Buy || t.TradeDirection == TradeDirection.Buy;

        private static bool IsCustomerSell(SecurityTransaction t) =>
            t.IsCasaCustomerTrade && t.CustomerTransactionType.HasValue
                ? t.CustomerTransactionType == BookingTransactionType.Sell
                : t.BookingTransactionType == BookingTransactionType.Sell || t.TradeDirection == TradeDirection.Sell;

        /// <summary>Settled book value: BookValue holds the settled cost (0 for a pending-only booking).</summary>
        private static decimal SettledBookOf(SecurityBooking b) =>
            b.SettlementStatus == SettlementStatus.Settled ? BvOf(b) : 0m;

        /// <summary>Pending (unsettled) book value: the UnsettledBookValue column, or a wholly-unsettled
        /// booking's book value when the column is not populated (fragmented discount path).</summary>
        private static decimal PendingBookOf(SecurityBooking b) =>
            b.UnsettledBookValue > 0m
                ? b.UnsettledBookValue
                : (b.SettlementStatus == SettlementStatus.UnSettled ? BvOf(b) : 0m);

        /// <summary>Total position book value = settled + pending.</summary>
        private static decimal TotalBookOf(SecurityBooking b) => SettledBookOf(b) + PendingBookOf(b);

        /// <summary>
        /// Build a { accountNumber → accountName } lookup from the PortfolioCategory entity
        /// so GL entries show the human-readable account name instead of the raw narration.
        /// Falls back to narration text in the caller when an account number is not mapped.
        /// </summary>
        private static Dictionary<string, string> BuildAccountNameLookup(PortfolioCategory? pc)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (pc == null) return d;

            void Add(string? num, string? name)
            {
                if (!string.IsNullOrWhiteSpace(num) && !string.IsNullOrWhiteSpace(name))
                    d.TryAdd(num, name);
            }

            Add(pc.FaceValueAccount, pc.FaceValueAccountName);
            Add(pc.CouponRecievableAccount, pc.CouponRecievableAccountName);
            Add(pc.Discount_PremiumAccount, pc.Discount_PremiumAccountName);
            Add(pc.PremiumAccount, pc.PremiumAccountName);
            Add(pc.PorLAccount, pc.PorLAccountName);
            Add(pc.NewInvestmentAccount, pc.NewInvestmentAccountName);
            Add(pc.Mtm_Adjustment_Account, pc.Mtm_Adjustment_AccountName);
            Add(pc.CBN_NostroAccount, pc.CBN_NostroAccountName);
            Add(pc.ReserveAccount, pc.ReserveAccountName);
            Add(pc.InterestIncomeAccount, pc.InterestIncomeAccountName);
            Add(pc.InterestBearingNetSettlementAccount, pc.InterestBearingNetSettlementAccountName);
            Add(pc.DiscountNetSettlementAccount, pc.DiscountNetSettlementAccountName);
            Add(pc.InterestBearingConsiderationAccount, pc.InterestBearingConsiderationAccountName);
            Add(pc.DiscountConsiderationAccount, pc.DiscountConsiderationAccountName);
            Add(pc.ShortSaleHoldingAccount, pc.ShortSaleHoldingAccountName);
            Add(pc.ShortSaleFaceValueAccount, pc.ShortSaleFaceValueAccountName);
            Add(pc.InterestExpenseAccount, pc.InterestExpenseAccountName);
            Add(pc.AccruedInterestPayableAccount, pc.AccruedInterestPayableAccountName);

            return d;
        }

        /// <summary>
        /// Parse JournalPayload JSON safely; returns null on failure.
        /// </summary>
        private static JournalPostModel? TryParseJournal(string payload)
        {
            if (string.IsNullOrWhiteSpace(payload)) return null;
            try { return JsonSerializer.Deserialize<JournalPostModel>(payload, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
            catch { return null; }
        }

        private static string TransactionEventLabel(BookingTransactionType t) => t switch
        {
            BookingTransactionType.Buy => "Purchase",
            BookingTransactionType.Sell => "Sale",
            BookingTransactionType.DailyAccrual => "Daily Accrual",
            BookingTransactionType.CouponPayment => "Coupon Payment",
            BookingTransactionType.Settlement => "Settlement",
            BookingTransactionType.ManualCorrection => "Amortisation",
            _ => t.ToString()
        };

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 1 — Portfolio Detail
        // GET v1/booking/portfolio/{category}
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<PortfolioDetailResponse>> GetPortfolioDetail(
            string categoryStr, int page, int pageSize, string? search,
            DateOnly? chartStart, DateOnly? chartEnd, AppUser user)
        {
            var cat = ParseCategory(categoryStr);
            var today = DateOnly.FromDateTime(DateTime.Today);

            // ── 1. Load all bookings for this portfolio category ──────────────
            var all = (await _repo.GetAllQueryable(null, null, null))
                .Where(b => b.Portfolio_Type_Category == cat)
                .ToList();

            // Classify by POSITION STATE: an OPEN short (Sell-typed booking with FaceValue != 0) is a live
            // position and must appear in holdings; only a fully-closed (FaceValue == 0) Sell booking is a
            // realized sell. Operational types (ThirdParty/SoloTrade/Settlement) are never holdings.
            var holdings = all
                .Where(b => b.BookingTransactionType != BookingTransactionType.ThirdParty
                         && b.BookingTransactionType != BookingTransactionType.SoloTrade
                         && b.BookingTransactionType != BookingTransactionType.Settlement
                         && (b.BookingTransactionType != BookingTransactionType.Sell || b.FaceValue != 0m) // closed Sell = realized, not a holding
                         && (b.FaceValue != 0m || b.BookValue != 0m || b.Consideration != 0m // SEC-214/291: drop fully-flat (sold) positions; open shorts & consideration-tracked holdings still render
                             || b.MaturityProcessingStatus == MaturityProcessingStatus.Completed)) // a fully matured position also goes flat, but stays visible as a zero-balance row rather than disappearing
                .ToList();

            var sells = all
                 .Where(b => b.BookingTransactionType == BookingTransactionType.Sell && b.FaceValue == 0m)
                 .ToList();

            // Apply date filter by ValueDate across all data sections.
            if (chartStart.HasValue)
            {
                holdings = holdings.Where(b => b.ValueDate >= chartStart.Value).ToList();
                sells = sells.Where(b => b.ValueDate >= chartStart.Value).ToList();
            }
            if (chartEnd.HasValue)
            {
                holdings = holdings.Where(b => b.ValueDate <= chartEnd.Value).ToList();
                sells = sells.Where(b => b.ValueDate <= chartEnd.Value).ToList();
            }

            // ── 2. Balances ───────────────────────────────────────────────────
            // Note: MvOf is defined after mtmRecords are loaded (section 4b). We compute
            // market value totals after that. For now store BV and MTM sums used in Profitability.
            var totalBV = holdings.Sum(BvOf);
            var totalMtm = holdings.Sum(b => b.Mtm_Adjustment_Amount);
            var settledBV = holdings.Sum(SettledBookOf);
            var unsettBV = holdings.Sum(PendingBookOf);

            // ── 3. Profitability ──────────────────────────────────────────────
            // Covered-short realized (closed Sell bookings) PLUS long-sale realized (stored on sell txns, #5).
            var realizedTxByBooking = await RealizedPlByBookingAsync(all.Select(b => b.Id).ToList());
            var realizedPL = sells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium))
                            + realizedTxByBooking.Values.Sum();

            // Weighted Average EIR: Σ(BV × PortfolioEIR) / ΣBV
            var eirNum = holdings.Sum(b => b.PortfolioEIR * BvOf(b));
            var avgEIR = totalBV > 0 ? eirNum / totalBV : 0m;

            // Weighted Average Yield: from Product.CouponRate
            var holdingProductIds = holdings.Select(b => b.ProductId).Distinct().ToList();
            var holdingProducts = (await _repoProduct.GetAsync(p => holdingProductIds.Contains(p.Id)))
                .Where(p => p.CouponRate.HasValue && p.CouponRate.Value > 0)
                .ToDictionary(p => p.Id, p => p.CouponRate!.Value);

            var wayNum = holdings.Where(b => holdingProducts.ContainsKey(b.ProductId))
                                  .Sum(b => b.Position * holdingProducts[b.ProductId]);
            var wayDen = holdings.Where(b => holdingProducts.ContainsKey(b.ProductId) && b.Position > 0).Sum(b => b.Position);
            var avgWAY = wayDen > 0 ? wayNum / wayDen : 0m;

            var profitability = new PortfolioProfitability
            {
                UnrealizedPLOrOCI = Math.Round(totalMtm, 12),
                RealizedPL = Math.Round(realizedPL, 12),
                AccruedInterest = Math.Round(holdings.Sum(b => b.AccruedInterest), 12),
                PremiumDiscountRemaining = Math.Round(holdings.Sum(b => b.Discount_Premium), 12),
                // ×100: PortfolioEIR is stored as a fraction (0.13 = 13%); surface it as a percentage so
                // the UI's appended "%" reads correctly, matching how WeightedAverageYield is already ×100'd.
                WeightedAverageEIR = Math.Round(avgEIR * 100m, 12),
                WeightedAverageYield = Math.Round(avgWAY, 12), // was 4
                WeightedAverageCost = WeightedAverageCostOf(holdings)
            };

            // ── 4. Charts ─────────────────────────────────────────────────────

            // Load MTM records first so we can build the market-value helper used by all chart sections.
            var securityNames = holdings.Select(b => b.SecurityName).Distinct().ToList();
            var mtmRecords = (await _repoMtmInstrument.GetAsync(m => securityNames.Contains(m.InstrumentName))).ToList();

            // Latest quoted price per security (from all-time MTM records, unfiltered by chart period).
            // Market Value = FaceValue × QuotedPrice / 100 per booking; falls back to BvOf + MTM.
            var latestPriceMap = mtmRecords
                .Where(m => !string.IsNullOrEmpty(m.InstrumentName))
                .GroupBy(m => m.InstrumentName)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(m => m.RevaluationDate).First().NewPrice ?? 0m);

            decimal MvOf(SecurityBooking b) =>
                 !string.IsNullOrEmpty(b.SecurityName)
                    && latestPriceMap.TryGetValue(b.SecurityName, out var qp) && qp > 0
                    ? Math.Round(b.FaceValue * qp / 100m, 12)
                    : Math.Round(BvOf(b) + b.Mtm_Adjustment_Amount, 12);

            // Build Balances now that MvOf is available
            var balances = new PortfolioBalances
            {
                TotalFaceValue = Math.Round(holdings.Sum(TotalFaceOf), 12),
                TotalBookValue = Math.Round(holdings.Sum(TotalBookOf), 12),
                TotalMarketValue = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => MvOf(b)) + unsettBV, 12),
                SettledBookValue = Math.Round(settledBV, 12),
                UnsettledBookValue = Math.Round(unsettBV, 12),
                SettledMarketValue = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => MvOf(b)), 12),
                UnsettledMarketValue = Math.Round(unsettBV, 12)
            };

            // 4a. Maturity Buckets
            var buckets = new[] { "0-7d", "8-30d", "31-90d", "91-180d", "181-365d", "1-3y", "3y+" };
            var bucketMap = holdings.GroupBy(b =>
            {
                var days = (b.MaturityDate.ToDateTime(TimeOnly.MinValue) - DateTime.Today).Days;
                return MaturityBucket(Math.Max(days, 0));
            }).ToDictionary(g => g.Key,
                            g => Math.Round(g.Sum(b => MvOf(b)), 12));

            var maturityBuckets = buckets.Select(b => new MaturityBucketData
            {
                Bucket = b,
                MarketValue = bucketMap.TryGetValue(b, out var v) ? v : 0m
            }).ToList();

            // 4b. P&L Movement Over Time (from MTM records, date-filtered)
            if (chartStart.HasValue)
                mtmRecords = mtmRecords.Where(m => m.RevaluationDate >= chartStart.Value).ToList();
            if (chartEnd.HasValue)
                mtmRecords = mtmRecords.Where(m => m.RevaluationDate <= chartEnd.Value).ToList();

            var plOverTime = mtmRecords
                .GroupBy(m => m.RevaluationDate)
                .OrderBy(g => g.Key)
                .Select(g => new PLMovementPoint
                {
                    Date = g.Key.ToString("dd/MM"),
                    PL = Math.Round(g.Sum(m => m.MtmAdjustmentAmount), 12)
                }).ToList();

            // 4c. Concentration by Issuer — uses date-filtered holdings already applied above
            var issuerScope = holdings;

            // Concentration by Issuer: (Fair Value or Carrying Amount of issuer assets) / Total × 100
            // Fair Value = FaceValue × QuotedPrice / 100 (or BvOf + MTM as fallback)
            var issuerTotal = issuerScope.Sum(b => MvOf(b));
            var concentration = issuerScope
                .Where(b => !string.IsNullOrEmpty(b.Issuer))
                .GroupBy(b => b.Issuer)
                .Select(g =>
                {
                    var val = Math.Round(g.Sum(b => MvOf(b)), 12);
                    return new IssuerConcentration
                    {
                        Issuer = g.Key,
                        Value = val,
                        Percentage = issuerTotal > 0 ? Math.Round(val / issuerTotal * 100, 2) : 0m
                    };
                })
                .OrderByDescending(i => i.Value)
                .ToList();
            // 4d. Holdings Allocation (IB vs Discount) — uses date-filtered holdings already applied above
            var ibValue = holdings.Where(b => b.ProductType == ProductType.InterestBearing).Sum(b => b.Position);
            var diValue = holdings.Where(b => b.ProductType == ProductType.NonInterestBearing).Sum(b => b.Position);
            var hTotal = ibValue + diValue;
            var holdingsAlloc = new HoldingsAllocationData
            {
                TotalValue = Math.Round(hTotal, 12),
                InterestBearingValue = Math.Round(ibValue, 12),
                DiscountInstrumentValue = Math.Round(diValue, 12),
                InterestBearingPercentage = hTotal > 0 ? Math.Round(ibValue / hTotal * 100, 2) : 0,
                DiscountInstrumentPercentage = hTotal > 0 ? Math.Round(diValue / hTotal * 100, 2) : 0
            };

            var charts = new PortfolioCharts
            {
                MaturityBuckets = maturityBuckets,
                PLMovementOverTime = plOverTime,
                ConcentrationByIssuer = concentration,
                HoldingsAllocation = holdingsAlloc
            };

            // ── 5. Sub-Portfolios table ───────────────────────────────────────
            // Which sub-portfolios get a row is decided by TRADE HISTORY, not by live holdings: a
            // sub-portfolio whose only position went flat (e.g. a short fully covered with no long
            // created — a closed Sell at FaceValue 0) must stay visible, with zero balances and the
            // realized P&L of the cover. Balances are still summed from `holdings` only, so flat /
            // closed positions contribute 0. Operational rows (ThirdParty / SoloTrade / Settlement)
            // never create a row. Same ValueDate filter as holdings.
            var tradeBookings = all
                .Where(b => b.BookingTransactionType != BookingTransactionType.ThirdParty
                         && b.BookingTransactionType != BookingTransactionType.SoloTrade
                         && b.BookingTransactionType != BookingTransactionType.Settlement)
                .Where(b => !chartStart.HasValue || b.ValueDate >= chartStart.Value)
                .Where(b => !chartEnd.HasValue || b.ValueDate <= chartEnd.Value)
                .ToList();
            var holdingsBySub = holdings.ToLookup(b => b.SubPortfolioId ?? Guid.Empty);

            //var subPortfolioIds = holdings.Where(b => b.SubPortfolioId.HasValue)
            //                              .Select(b => b.SubPortfolioId!.Value).Distinct().ToList();
            var subPortfolioIds = tradeBookings.Where(b => b.SubPortfolioId.HasValue)
                                               .Select(b => b.SubPortfolioId!.Value).Distinct().ToList();
            var subPortfolioEntities = (await _repoSubPortfolio.GetAsync(sp => subPortfolioIds.Contains(sp.Id)))
                .ToDictionary(sp => sp.Id, sp => sp);

            //var subGroups = holdings.GroupBy(b => b.SubPortfolioId ?? Guid.Empty).ToList();
            var subGroups = tradeBookings.GroupBy(b => b.SubPortfolioId ?? Guid.Empty).ToList();

            // Unsettled TRADE (transaction) counts per sub-portfolio — a consolidated booking can hold
            // several unsettled trades (e.g. 2 buys + 1 sell), so counting unsettled bookings under-reports.
            var catBookingIds = all.Select(b => b.Id).Distinct().ToList();
            var bookingToSub = all.GroupBy(b => b.Id).ToDictionary(gb => gb.Key, gb => gb.First().SubPortfolioId ?? Guid.Empty);
            var unsettledTradesBySub = (await _repoSecurityTransaction.GetAsync(t =>
                    catBookingIds.Contains(t.SecurityBookingId)
                    && t.SettlementStatus == SettlementStatus.UnSettled))
                .Where(t => bookingToSub.ContainsKey(t.SecurityBookingId))
                .GroupBy(t => bookingToSub[t.SecurityBookingId])
                .ToDictionary(gr => gr.Key, gr => gr.Count());

            var subRows = subGroups.Select(g =>
            {
                var spId = g.Key;
                var spEnt = spId != Guid.Empty && subPortfolioEntities.TryGetValue(spId, out var s) ? s : null;
                //var items = g.ToList();
                var items = holdingsBySub[spId].ToList(); // live positions only — empty for a fully covered short

                var bv = items.Sum(BvOf);   // settled book basis (used for EIR weighting)
                var mtm = items.Sum(b => b.Mtm_Adjustment_Amount);
                var sBV = items.Sum(SettledBookOf);   // settled book value
                var uBV = items.Sum(PendingBookOf);   // pending book value
                var tBV = items.Sum(TotalBookOf);     // total = settled + pending
                var sFV = items.Sum(SettledFaceOf);
                var uFV = items.Sum(PendingFaceOf);
                var fv = items.Sum(TotalFaceOf);

                // Market value: settled positions are marked to market (MvOf); unsettled lots are not
                // yet valued, so their market value = their pending book value.
                var sMV = items.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => MvOf(b));
                var uMV = uBV;
                var totalMV = sMV + uMV;

                // Weighted EIR
                var eirN = items.Sum(b => b.PortfolioEIR * BvOf(b));
                var spEIR = bv > 0 ? eirN / bv : 0m;

                // Realized P&L for this sub-portfolio
                //var spRealized = all.Where(b => b.SubPortfolioId == spId)
                //                   .Sum(b => realizedByBooking.GetValueOrDefault(b.Id, 0m));
                var spSells = sells.Where(b => b.SubPortfolioId == spId).ToList();
                var spRealized = spSells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium))
                               + all.Where(b => b.SubPortfolioId == spId).Sum(b => realizedTxByBooking.GetValueOrDefault(b.Id, 0m));


                // Unsettled TRADE (transaction) count for this sub-portfolio.
                var unsettled = unsettledTradesBySub.TryGetValue(spId, out var utc) ? utc : 0;

                // Last trade date
                var lastTrade = all.Where(b => b.SubPortfolioId == spId)
                                   .OrderByDescending(b => b.Updated_At)
                                   .FirstOrDefault()?.Updated_At;

                return new SubPortfolioRow
                {
                    SubPortfolioId = spId == Guid.Empty ? null : spId,
                    SubPortfolioName = spEnt?.SubPortfolioName ?? items.FirstOrDefault()?.SubPortfolioName ?? "Unassigned",
                    Currency = spEnt?.SubPortfolioCurrency ?? items.FirstOrDefault()?.Currency ?? "NGN",
                    FaceValue = new SutValue { Settled = Math.Round(sFV, 12), Unsettled = Math.Round(uFV, 12), Total = Math.Round(fv, 12) },
                    BookValue = new SutValue { Settled = Math.Round(sBV, 12), Unsettled = Math.Round(uBV, 12), Total = Math.Round(tBV, 12) },
                    MarketValue = new SutValue { Settled = Math.Round(sMV, 12), Unsettled = Math.Round(uMV, 12), Total = Math.Round(totalMV, 12) },
                    UnrealizedPLOrOCI = Math.Round(mtm, 12),
                    RealizedPL = Math.Round(spRealized, 12),
                    AccruedInterest = Math.Round(items.Sum(b => b.AccruedInterest), 12),
                    PremiumDiscount = Math.Round(items.Sum(b => b.Discount_Premium), 12),
                    AverageEIRWeighted = Math.Round(spEIR * 100m, 12), // ×100: fraction → percentage (see GetPortfolioDetail)
                    WeightedAverageCost = WeightedAverageCostOf(items),
                    InstrumentsCount = items.Select(b => b.ProductId).Distinct().Count(),
                    UnsettledTrades = unsettled,
                    LastTradeDate = lastTrade
                };
            });

            // Apply search filter on sub-portfolio name
            if (!string.IsNullOrWhiteSpace(search))
                subRows = subRows.Where(r => r.SubPortfolioName.Contains(search, StringComparison.OrdinalIgnoreCase));

            var subList = subRows.OrderByDescending(r => r.LastTradeDate).ToList();
            var totalSP = subList.Count;
            var pagedSP = subList.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            var response = new PortfolioDetailResponse
            {
                AsOfDate = DateTime.UtcNow,
                Category = CategoryLabel(cat),
                UnrealizedLabel = UnrealizedLabel(cat),
                Balances = balances,
                Profitability = profitability,
                Charts = charts,
                SubPortfolios = pagedSP,
                TotalSubPortfolioCount = totalSP,
                Page = page,
                PageSize = pageSize
            };

            return new AppResponse<PortfolioDetailResponse>(response, $"{CategoryLabel(cat)} Portfolio Detail");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 2 — Sub-Portfolio Detail
        // GET v1/booking/sub-portfolio/{subPortfolioId}
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<SubPortfolioDetailResponse>> GetSubPortfolioDetail(Guid subPortfolioId, int page, int pageSize, string? search, DateOnly? startDate, DateOnly? endDate, AppUser user)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            // ── 1. Load bookings ──────────────────────────────────────────────
            var all = (await _repo.GetAllQueryable(null, null, null))
                .Where(b => b.SubPortfolioId == subPortfolioId)
                .ToList();


            // Classify by POSITION STATE: an OPEN short (Sell-typed booking with FaceValue != 0) is a live
            // position and must appear in holdings; only a fully-closed (FaceValue == 0) Sell booking is a
            // realized sell. Operational types (ThirdParty/SoloTrade/Settlement) are never holdings.
            var holdings = all
                .Where(b => b.BookingTransactionType != BookingTransactionType.ThirdParty
                         && b.BookingTransactionType != BookingTransactionType.SoloTrade
                         && b.BookingTransactionType != BookingTransactionType.Settlement
                         && (b.BookingTransactionType != BookingTransactionType.Sell || b.FaceValue != 0m) // closed Sell = realized, not a holding
                         && (b.FaceValue != 0m || b.BookValue != 0m || b.Consideration != 0m // SEC-214/291: drop fully-flat (sold) positions; open shorts & consideration-tracked holdings still render
                             || b.MaturityProcessingStatus == MaturityProcessingStatus.Completed)) // a fully matured position also goes flat, but stays visible as a zero-balance row rather than disappearing
                .ToList();

            var sells = all.Where(b => b.BookingTransactionType == BookingTransactionType.Sell && b.FaceValue == 0m).ToList();

            // Apply date filter by ValueDate across all data sections.
            if (startDate.HasValue)
            {
                holdings = holdings.Where(b => b.ValueDate >= startDate.Value).ToList();
                sells = sells.Where(b => b.ValueDate >= startDate.Value).ToList();
            }
            if (endDate.HasValue)
            {
                holdings = holdings.Where(b => b.ValueDate <= endDate.Value).ToList();
                sells = sells.Where(b => b.ValueDate <= endDate.Value).ToList();
            }

            // ── 2. Sub-portfolio entity ───────────────────────────────────────
            var spEnt = (await _repoSubPortfolio.GetAsync(sp => sp.Id == subPortfolioId)).FirstOrDefault();

            // ── 3. KPIs ───────────────────────────────────────────────────────
            var totalBV = holdings.Sum(BvOf);
            var totalMtm = holdings.Sum(b => b.Mtm_Adjustment_Amount);

            var eirNum = holdings.Sum(b => b.PortfolioEIR * BvOf(b));
            var avgEIR = totalBV > 0 ? eirNum / totalBV : 0m;
            // Covered-short realized (closed Sell bookings) PLUS long-sale realized (stored on sell txns, #5).
            var realizedTxByBooking = await RealizedPlByBookingAsync(all.Select(b => b.Id).ToList());
            var realizedPL = sells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium))
                             + realizedTxByBooking.Values.Sum();

            // Which instruments get a row is decided by TRADE HISTORY, not live holdings — same fix as
            // GetPortfolioDetail's Sub-Portfolios table (see "Keep sub-portfolio visible on Portfolio
            // screen after a short is fully covered"): an instrument whose only position went flat (a
            // short fully covered with no long created) must stay visible here too, with zero balances
            // and the cover's realized P&L, instead of vanishing from the Instruments table entirely.
            // Balances below are still summed from `holdingsByProduct` (live only), so a flat position
            // contributes 0 there.
            var tradeBookings = all
                .Where(b => b.BookingTransactionType != BookingTransactionType.ThirdParty
                         && b.BookingTransactionType != BookingTransactionType.SoloTrade
                         && b.BookingTransactionType != BookingTransactionType.Settlement)
                .Where(b => !startDate.HasValue || b.ValueDate >= startDate.Value)
                .Where(b => !endDate.HasValue || b.ValueDate <= endDate.Value)
                .ToList();
            var holdingsByProduct = holdings.ToLookup(b => b.ProductId);

            // ── 4. Products lookup (for instrument metadata) ──────────────────
            var productIds = tradeBookings.Select(b => b.ProductId).Distinct().ToList();
            var products = (await _repoProduct.GetAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id, p => p);

            // ── 5. MTM records (latest per instrument for price status) ───────
            var secNames = holdings.Select(b => b.SecurityName).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();

            var mtmLatest = (await _repoMtmInstrument.GetAsync(m => secNames.Contains(m.InstrumentName)))
                .Where(m => !string.IsNullOrEmpty(m.InstrumentName))
                .GroupBy(m => m.InstrumentName)
                .ToDictionary(g => g.Key,
                              g => g.OrderByDescending(m => m.RevaluationDate).First());

            // Market value = FaceValue × latest quoted clean price / 100 (same as GetPortfolioDetail /
            // GetInstrumentDetail). Adding Mtm_Adjustment to BookValue double-counts for FVPL — the Valuation
            // engine already resets FVPL BookValue to fair value, so the day's movement is added twice
            // (a 10,000,000 @ 104 position showed market value 10,600,298 instead of 10,400,000). Falls back
            // to BookValue + Mtm only when no price has ever been quoted for the instrument.
            decimal MvOf(SecurityBooking b) =>
                !string.IsNullOrEmpty(b.SecurityName)
                    && mtmLatest.TryGetValue(b.SecurityName, out var mvRec) && mvRec.NewPrice is decimal qp && qp > 0
                    ? Math.Round(b.FaceValue * qp / 100m, 12)
                    : Math.Round(BvOf(b) + b.Mtm_Adjustment_Amount, 12);

            // ── 6. Instruments table — group by ProductId ─────────────────────
            var instrumentGroups = tradeBookings.GroupBy(b => b.ProductId).ToList();

            var instrumentRows = instrumentGroups.Select(g =>
            {
                var items = holdingsByProduct[g.Key].ToList(); // live positions only — empty for a fully covered short
                var sample = g.OrderByDescending(b => b.Updated_At).First();
                products.TryGetValue(g.Key, out var prod);

                var bv = items.Sum(BvOf);   // settled book basis (used for EIR weighting)
                var mtm = items.Sum(b => b.Mtm_Adjustment_Amount);
                var sBV = items.Sum(SettledBookOf);   // settled book value
                var uBV = items.Sum(PendingBookOf);   // pending book value
                var tBV = items.Sum(TotalBookOf);     // total = settled + pending
                var sFV = items.Sum(SettledFaceOf);
                var uFV = items.Sum(PendingFaceOf);
                var fv = items.Sum(TotalFaceOf);
                var sMV = items.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(MvOf); // settled marked to market (FaceValue × price/100), not sBV + mtm (double-counts FVPL)
                var uMV = uBV;         // pending market = pending book (unsettled lots carry no MTM)

                var iEirNum = items.Sum(b => b.PortfolioEIR * BvOf(b));
                var iEIR = bv > 0 ? iEirNum / bv : 0m;

                var iSells = sells.Where(b => b.ProductId == g.Key).ToList();
                var iRealPL = iSells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium))
                            + all.Where(b => b.ProductId == g.Key).Sum(b => realizedTxByBooking.GetValueOrDefault(b.Id, 0m));

                mtmLatest.TryGetValue(sample.SecurityName ?? string.Empty, out var latestMtm);

                return new InstrumentRow
                {
                    BookingId = sample.Id,
                    InstrumentCode = prod?.SecurityCode ?? sample.SecurityCode,
                    InstrumentName = prod?.ProductName ?? prod?.InstrumentName ?? sample.SecurityName,
                    InstrumentType = sample.ProductType == ProductType.InterestBearing ? "Interest Bearing" : "Discount",
                    Issuer = prod?.Issuer ?? sample.Issuer ?? string.Empty,
                    Currency = sample.Currency ?? prod?.Currency ?? "NGN",
                    MaturityDate = sample.MaturityDate,
                    TenorRemaining = FormatTenor(sample.MaturityDate),
                    CouponRate = prod?.CouponRate,
                    FaceValue = new SutValue { Settled = Math.Round(sFV, 12), Unsettled = Math.Round(uFV, 12), Total = Math.Round(fv, 12) },
                    BookValue = new SutValue { Settled = Math.Round(sBV, 12), Unsettled = Math.Round(uBV, 12), Total = Math.Round(tBV, 12) },
                    MarketValue = new SutValue { Settled = Math.Round(sMV, 12), Unsettled = Math.Round(uMV, 12), Total = Math.Round(sMV + uMV, 12) },
                    CleanPrice = Math.Round(sample.Price, 12), // was 4
                    DirtyPrice = Math.Round(sample.DirtyPrice, 12), // was 4
                    UnrealizedPLOrOCI = Math.Round(mtm, 12),
                    RealizedPL = Math.Round(iRealPL, 12),
                    AccruedInterest = Math.Round(items.Sum(b => b.AccruedInterest), 12),
                    PremiumDiscount = Math.Round(items.Sum(b => b.Discount_Premium), 12),
                    AverageEIRWeighted = Math.Round(iEIR * 100m, 12), // ×100: fraction → percentage (see GetPortfolioDetail)
                    WeightedAverageCost = WaPriceOf(items),
                    LastPriceDate = latestMtm?.RevaluationDate.ToDateTime(TimeOnly.MinValue),
                    PriceSourceStatus = latestMtm?.NewPrice.HasValue == true ? "Okay" : "Missing"
                };
            });

            if (!string.IsNullOrWhiteSpace(search))
                instrumentRows = instrumentRows.Where(r =>
                    r.InstrumentName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    r.InstrumentCode.Contains(search, StringComparison.OrdinalIgnoreCase));

            var instrList = instrumentRows.OrderByDescending(r => r.MaturityDate).ToList();
            var totalInstr = instrList.Count;
            var pagedInstr = instrList.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            var cat = holdings.FirstOrDefault()?.Portfolio_Type_Category ?? Portfolio_Type_Category.FVPL;

            // Count unsettled TRADES (transactions), not unsettled bookings — a consolidated booking can
            // hold several unsettled trades (e.g. 2 buys + 1 sell), so counting bookings under-reports.
            var spBookingIds = all.Select(b => b.Id).ToList();
            var unsettledTradeCount = (await _repoSecurityTransaction.GetAsync(t =>
                spBookingIds.Contains(t.SecurityBookingId)
                && t.SettlementStatus == SettlementStatus.UnSettled)).Count();

            var response = new SubPortfolioDetailResponse
            {
                SubPortfolioId = subPortfolioId,
                SubPortfolioName = spEnt?.SubPortfolioName ?? holdings.FirstOrDefault()?.SubPortfolioName ?? "Unknown",
                AsOfDate = DateTime.UtcNow,
                Portfolio = CategoryLabel(cat),
                BaseCurrency = spEnt?.SubPortfolioCurrency ?? holdings.FirstOrDefault()?.Currency ?? "NGN",
                TotalFaceValue = Math.Round(holdings.Sum(TotalFaceOf), 12),
                TotalBookValue = Math.Round(holdings.Sum(TotalBookOf), 12),
                // Settled positions marked to market (MvOf); unsettled lots at book. Was TotalBookOf +
                // totalMtm, which double-counts FVPL (BookValue already reset to fair value by Valuation).
                TotalMarketValue = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(MvOf) + holdings.Sum(PendingBookOf), 12),
                SettledFaceValue = Math.Round(holdings.Sum(SettledFaceOf), 12),
                UnsettledFaceValue = Math.Round(holdings.Sum(PendingFaceOf), 12),
                SettledBookValue = Math.Round(holdings.Sum(SettledBookOf), 12),
                UnsettledBookValue = Math.Round(holdings.Sum(PendingBookOf), 12),
                UnrealizedPLOrOCI = Math.Round(totalMtm, 12),
                RealizedPL = Math.Round(realizedPL, 12),
                AccruedInterest = Math.Round(holdings.Sum(b => b.AccruedInterest), 12),
                PremiumDiscountRemaining = Math.Round(holdings.Sum(b => b.Discount_Premium), 12),
                WeightedAverageEIR = Math.Round(avgEIR * 100m, 12), // ×100: fraction → percentage (see GetPortfolioDetail)
                WeightedAverageCost = WaPriceOf(holdings),
                InstrumentsCount = totalInstr,
                UnsettledTrades = unsettledTradeCount,
                Instruments = pagedInstr,
                TotalInstrumentCount = totalInstr,
                Page = page,
                PageSize = pageSize
            };

            return new AppResponse<SubPortfolioDetailResponse>(response, "Sub-Portfolio Detail");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 2b — Customer Sub-Account Instruments
        // GET v1/CustomerPortfolio/subaccount/{subAccountId}/instruments
        // Same shape as Sub-Portfolio Detail (ENDPOINT 2), scoped by the customer's
        // SubAccountId instead of the bank-category SubPortfolioId.
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<SubAccountInstrumentsResponse>> GetSubAccountInstruments(Guid subAccountId, int page, int pageSize, string? search, DateOnly? startDate, DateOnly? endDate, AppUser user)
        {
            // ── 1. Sub-account entity ──────────────────────────────────────────
            var subAccount = await _repoSubAccount.GetBy(sa => sa.Id == subAccountId);
            if (subAccount == null) throw new ValidationException("Sub-account not found.");

            var subAccountIdText = subAccountId.ToString();

            // ── 2. Load transactions for this sub-account ──────────────────────
            // SecurityTransaction.SubAccountId is stored as a string (Guid.ToString()).
            // We drive the instruments list and all aggregations from transactions so
            // the page reflects the actual trade history recorded against this sub-account
            // rather than the consolidated booking positions, which may span multiple
            // sub-accounts or be updated by non-customer-facing settlement processes.
            var allTxns = (await _repoSecurityTransaction.GetAsync(
                t => t.SubAccountId == subAccountIdText)).ToList();

            // Trade types — classify by direction / transaction type. CASA customer trades store the
            // TREASURY's side on BookingTransactionType/TradeDirection (an FE Buy is the treasury buying
            // FROM the customer, i.e. the customer is selling) — this view is customer-facing, so it must
            // classify by the customer's own side (CustomerTransactionType) for those trades, matching the
            // same fix already applied to GetTradeDetails / MapSubAccountInstrumentTradeHistoryRow.
            //var buyTxns = allTxns
            //    .Where(t => t.IsCasaCustomerTrade && t.CustomerTransactionType.HasValue
            //        ? t.CustomerTransactionType == BookingTransactionType.Buy
            //        : (t.BookingTransactionType == BookingTransactionType.Buy || t.TradeDirection == TradeDirection.Buy))
            //    .ToList();

            //var sellTxns = allTxns
            //    .Where(t => t.IsCasaCustomerTrade && t.CustomerTransactionType.HasValue
            //        ? t.CustomerTransactionType == BookingTransactionType.Sell
            //        : (t.BookingTransactionType == BookingTransactionType.Sell || t.TradeDirection == TradeDirection.Sell))
            //    .ToList();
            // Same rule as each instrument row (BuildSubAccountInstrumentRowFromTransactions), so the
            // header totals always equal the sum of the rows.
            var buyTxns = allTxns.Where(IsCustomerBuy).ToList();
            var sellTxns = allTxns.Where(IsCustomerSell).ToList();

            // Apply date filter by ValueDate
            if (startDate.HasValue)
            {
                buyTxns  = buyTxns.Where(t => t.ValueDate >= startDate.Value).ToList();
                sellTxns = sellTxns.Where(t => t.ValueDate >= startDate.Value).ToList();
            }
            if (endDate.HasValue)
            {
                buyTxns  = buyTxns.Where(t => t.ValueDate <= endDate.Value).ToList();
                sellTxns = sellTxns.Where(t => t.ValueDate <= endDate.Value).ToList();
            }

            // ── 3. KPIs from transactions ──────────────────────────────────────
            // Net face value = buys - sells (open position)
            var netFV       = buyTxns.Sum(t => Math.Abs(t.FaceValue)) - sellTxns.Sum(t => Math.Abs(t.FaceValue));
            var totalBV     = buyTxns.Sum(t => t.BookValue) - sellTxns.Sum(t => t.BookValue);
            var settledFV   = buyTxns.Where(t => t.SettlementStatus == SettlementStatus.Settled).Sum(t => Math.Abs(t.FaceValue))
                            - sellTxns.Where(t => t.SettlementStatus == SettlementStatus.Settled).Sum(t => Math.Abs(t.FaceValue));
            var unsettledFV = buyTxns.Where(t => t.SettlementStatus == SettlementStatus.UnSettled).Sum(t => Math.Abs(t.FaceValue))
                            - sellTxns.Where(t => t.SettlementStatus == SettlementStatus.UnSettled).Sum(t => Math.Abs(t.FaceValue));
            var settledBV   = buyTxns.Where(t => t.SettlementStatus == SettlementStatus.Settled).Sum(t => t.BookValue)
                            - sellTxns.Where(t => t.SettlementStatus == SettlementStatus.Settled).Sum(t => t.BookValue);
            var unsettledBV = buyTxns.Where(t => t.SettlementStatus == SettlementStatus.UnSettled).Sum(t => t.BookValue)
                            - sellTxns.Where(t => t.SettlementStatus == SettlementStatus.UnSettled).Sum(t => t.BookValue);
            var totalAccrued  = allTxns.Sum(t => t.AccruedInterest);
            var realizedPL    = sellTxns.Sum(t => t.RealizedPL);
            var unsettledCount = allTxns.Count(t => t.SettlementStatus == SettlementStatus.UnSettled);

            // ── 4. Products lookup (for instrument metadata) ──────────────────
            // SecurityCode is indexed but not unique, so a duplicate product record (e.g. from a
            // bad bulk upload) would otherwise crash ToDictionary here. Prefer the Active one when
            // duplicates exist, then the most recently updated, so the row still renders sensibly.
            var secCodes = allTxns.Select(t => t.SecurityCode).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
            var products = (await _repoProduct.GetAsync(p => secCodes.Contains(p.SecurityCode)))
                .GroupBy(p => p.SecurityCode)
                .ToDictionary(g => g.Key, g => g
                    .OrderByDescending(p => p.State == ProductState.Active)
                    .ThenByDescending(p => p.Updated_At)
                    .First());

            // ── 5. MTM records (latest per instrument for price status) ───────
            var secNames = allTxns.Select(t => t.SecurityName).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
            var mtmLatest = (await _repoMtmInstrument.GetAsync(m => secNames.Contains(m.InstrumentName)))
                .Where(m => !string.IsNullOrEmpty(m.InstrumentName))
                .GroupBy(m => m.InstrumentName)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.RevaluationDate).First());

            // ── 6. Instruments table — group by SecurityCode ──────────────────
            // Group all transactions by SecurityCode so each distinct instrument
            // becomes one row regardless of how many buy/sell trades exist for it.
            var instrumentGroups = allTxns
                .GroupBy(t => t.SecurityCode ?? string.Empty)
                .Where(g => !string.IsNullOrEmpty(g.Key))
                .ToList();

            var instrumentRows = instrumentGroups.Select(g =>
                BuildSubAccountInstrumentRowFromTransactions(g, products, mtmLatest));

            if (!string.IsNullOrWhiteSpace(search))
                instrumentRows = instrumentRows.Where(r =>
                    r.InstrumentName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    r.InstrumentCode.Contains(search, StringComparison.OrdinalIgnoreCase));

            var instrList = instrumentRows.OrderByDescending(r => r.MaturityDate).ToList();
            var totalInstr = instrList.Count;
            var pagedInstr = instrList.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            var response = new SubAccountInstrumentsResponse
            {
                SubAccountId       = subAccountId,
                SubAccountName     = subAccount.Name,
                DefaultAccountNumber = subAccount.AccountNumber,
                AsOfDate           = DateTime.UtcNow,
                BaseCurrency       = allTxns.FirstOrDefault()?.Currency ?? subAccount.Currency ?? "NGN",
                TotalFaceValue     = Math.Round(netFV, 12),
                TotalBookValue     = Math.Round(totalBV, 12),
                TotalMarketValue   = Math.Round(totalBV, 12),   // MTM adjustment not on SecurityTransaction; use BookValue as proxy
                SettledFaceValue   = Math.Round(settledFV, 12),
                UnsettledFaceValue = Math.Round(unsettledFV, 12),
                SettledBookValue   = Math.Round(settledBV, 12),
                UnsettledBookValue = Math.Round(unsettledBV, 12),
                UnrealizedPLOrOCI  = 0m,                        // MTM not available on SecurityTransaction
                RealizedPL         = Math.Round(realizedPL, 12),
                AccruedInterest    = Math.Round(totalAccrued, 12),
                PremiumDiscountRemaining = 0m,                  // Discount_Premium not on SecurityTransaction
                WeightedAverageEIR = 0m,                        // PortfolioEIR not on SecurityTransaction
                WeightedAverageCost = netFV > 0 ? Math.Round(totalBV / netFV * 100m, 12) : 0m,
                InstrumentsCount   = totalInstr,
                UnsettledTrades    = unsettledCount,
                Instruments        = pagedInstr,
                TotalInstrumentCount = totalInstr,
                Page     = page,
                PageSize = pageSize
            };

            return new AppResponse<SubAccountInstrumentsResponse>(response, "Sub-Account Instruments");
        }

        /// <summary>
        /// Builds one Instruments-table row for GetSubAccountInstruments from a SecurityCode-grouped
        /// set of SecurityTransaction records. All values are derived from transaction history, making
        /// the response independent of the SecurityBooking aggregate position.
        /// </summary>
        private static InstrumentRow BuildSubAccountInstrumentRowFromTransactions(
            IGrouping<string, SecurityTransaction> g,
            Dictionary<string, Product> products,
            Dictionary<string, MarkToMarketInstrument> mtmLatest)
        {
            var sample = g.OrderByDescending(t => t.Updated_At).First();
            products.TryGetValue(g.Key, out var prod);

            //var buys  = g.Where(t => t.BookingTransactionType == BookingTransactionType.Buy  || t.TradeDirection == TradeDirection.Buy).ToList();
            //var sells = g.Where(t => t.BookingTransactionType == BookingTransactionType.Sell || t.TradeDirection == TradeDirection.Sell).ToList();
            // Customer's side, same rule as the header: a CASA customer Buy (stored as the treasury's Sell)
            // must add to this row, not subtract from it.
            var buys  = g.Where(IsCustomerBuy).ToList();
            var sells = g.Where(IsCustomerSell).ToList();

            var sFV = buys.Where(t => t.SettlementStatus == SettlementStatus.Settled).Sum(t => Math.Abs(t.FaceValue))
                    - sells.Where(t => t.SettlementStatus == SettlementStatus.Settled).Sum(t => Math.Abs(t.FaceValue));
            var uFV = buys.Where(t => t.SettlementStatus == SettlementStatus.UnSettled).Sum(t => Math.Abs(t.FaceValue))
                    - sells.Where(t => t.SettlementStatus == SettlementStatus.UnSettled).Sum(t => Math.Abs(t.FaceValue));
            var fv  = sFV + uFV;

            var sBV = buys.Where(t => t.SettlementStatus == SettlementStatus.Settled).Sum(t => t.BookValue)
                    - sells.Where(t => t.SettlementStatus == SettlementStatus.Settled).Sum(t => t.BookValue);
            var uBV = buys.Where(t => t.SettlementStatus == SettlementStatus.UnSettled).Sum(t => t.BookValue)
                    - sells.Where(t => t.SettlementStatus == SettlementStatus.UnSettled).Sum(t => t.BookValue);
            var tBV = sBV + uBV;

            var iRealPL = sells.Sum(t => t.RealizedPL);
            var wac     = fv > 0 ? Math.Round(tBV / fv * 100m, 12) : 0m;

            var maturityDate = prod?.MaturityDate ?? default;
            mtmLatest.TryGetValue(sample.SecurityName ?? string.Empty, out var latestMtm);

            return new InstrumentRow
            {
                BookingId       = sample.SecurityBookingId,
                InstrumentCode  = prod?.SecurityCode ?? sample.SecurityCode ?? g.Key,
                InstrumentName  = prod?.ProductName ?? prod?.InstrumentName ?? sample.SecurityName ?? string.Empty,
                InstrumentType  = prod?.ProductType == ProductType.InterestBearing ? "Interest Bearing" : "Discount",
                Issuer          = prod?.Issuer ?? string.Empty,
                Currency        = sample.Currency ?? prod?.Currency ?? "NGN",
                MaturityDate    = maturityDate,
                TenorRemaining  = FormatTenor(maturityDate),
                CouponRate      = prod?.CouponRate,
                FaceValue       = new SutValue { Settled = Math.Round(sFV, 12), Unsettled = Math.Round(uFV, 12), Total = Math.Round(fv, 12) },
                BookValue       = new SutValue { Settled = Math.Round(sBV, 12), Unsettled = Math.Round(uBV, 12), Total = Math.Round(tBV, 12) },
                MarketValue     = new SutValue { Settled = Math.Round(sBV, 12), Unsettled = Math.Round(uBV, 12), Total = Math.Round(tBV, 12) },
                CleanPrice      = Math.Round(sample.Price, 12),
                DirtyPrice      = Math.Round(sample.DirtyPrice, 12),
                UnrealizedPLOrOCI = 0m,
                RealizedPL      = Math.Round(iRealPL, 12),
                AccruedInterest = Math.Round(g.Sum(t => t.AccruedInterest), 12),
                PremiumDiscount = 0m,
                AverageEIRWeighted = 0m,
                WeightedAverageCost = wac,
                LastPriceDate   = latestMtm?.RevaluationDate.ToDateTime(TimeOnly.MinValue),
                PriceSourceStatus = latestMtm?.NewPrice.HasValue == true ? "Okay" : "Missing"
            };
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 3 — Instrument Detail Header
        // GET v1/booking/instrument/{bookingId}
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<InstrumentDetailResponse>> GetInstrumentDetail(Guid bookingId, AppUser user)
        {
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            if (booking == null) throw new ValidationException("Booking not found.");

            var product = (await _repoProduct.GetAsync(p => p.Id == booking.ProductId)).FirstOrDefault();

            var spName = string.Empty;
            if (booking.SubPortfolioId.HasValue)
            {
                var sp = (await _repoSubPortfolio.GetAsync(s => s.Id == booking.SubPortfolioId.Value)).FirstOrDefault();
                spName = sp?.SubPortfolioName ?? booking.SubPortfolioName ?? string.Empty;
            }

            // Next coupon date
            var nextCoupon = (await _repoCouponSchedule.GetAsync(
                c => c.SecurityBookingId == bookingId && !c.IsProcessed && c.CouponDate >= DateOnly.FromDateTime(DateTime.Today)))
                .OrderBy(c => c.CouponDate)
                .FirstOrDefault()?.CouponDate;

            // Alternatively use Product.NextCouponDate if no schedule record
            if (!nextCoupon.HasValue && product?.NextCouponDate.HasValue == true)
                nextCoupon = product.NextCouponDate;

            // Next settlement due (nearest unsettled transaction)
            var nextSettlement = (await _repoSecurityTransaction.GetAsync(
                t => t.SecurityBookingId == bookingId && t.SettlementStatus == SettlementStatus.UnSettled))
                .OrderBy(t => t.ValueDate)
                .FirstOrDefault()?.ValueDate;

            // Trade count
            var tradeCount = (await _repoSecurityTransaction.GetAsync(t => t.SecurityBookingId == bookingId)).Count();

            var metadata = new InstrumentMetadata
            {
                InstrumentCode = product?.SecurityCode ?? booking.SecurityCode,
                Issuer = product?.Issuer ?? booking.Issuer ?? string.Empty,
                Type = booking.ProductType == ProductType.InterestBearing ? "Interest Bearing" : "Discount",
                Currency = product?.Currency ?? booking.Currency ?? "NGN",
                IssueDate = product?.IssueDate,
                MaturityDate = booking.MaturityDate,
                CouponFrequency = CouponFrequencyLabel(product?.CouponFrequency),
                DayCountBasis = product != null ? CountBasisDescription(product.CountBasis) : "N/A"
            };

            var bv = BvOf(booking);
            // Market value prefers the latest quoted clean price (FaceValue × Price / 100), same as the
            // Portfolio Overview's MvOf: BookValue + Mtm_Adjustment_Amount double-counts for FVPL once MTM
            // has overwritten BookValue to fair value (today's movement gets added a second time). Falls
            // back to the old formula only when no quoted price exists yet for this security.
            var latestPrice = (await _repoMtmInstrument.GetAsync(m => m.InstrumentName == booking.SecurityName))
                .OrderByDescending(m => m.RevaluationDate)
                .FirstOrDefault()?.NewPrice;
            decimal mv;
            decimal unrealizedPnl;
            if (latestPrice is decimal qp && qp > 0)
            {
                mv = booking.FaceValue * qp / 100m;
                // Cumulative unrealized P&L/OCI since the position was opened: fair value vs. current
                // amortized cost basis (FaceValue + Premium - Discount). booking.Mtm_Adjustment_Amount is
                // NOT this figure for a long position — per the EOD Fair Value Valuation PRD (§7.1/§9),
                // FVPL's carrying amount resets to fair value every valuation cycle, so that field only
                // ever holds the latest run's single-day movement (correct for GL posting, wrong for this
                // display, which is why it disagreed with the Valuation History tab). Shorts are excluded:
                // §7.2 defines short P&L as a period-over-period fair-value delta, not vs. cost basis,
                // which is what Mtm_Adjustment_Amount already correctly holds for a short.
                unrealizedPnl = booking.FaceValue >= 0
                    ? mv - (booking.FaceValue + booking.Premium - booking.Discount)
                    : booking.Mtm_Adjustment_Amount;
            }
            else
            {
                mv = bv + booking.Mtm_Adjustment_Amount;
                unrealizedPnl = booking.Mtm_Adjustment_Amount;
            }

            var response = new InstrumentDetailResponse
            {
                AsOfDate = DateTime.UtcNow,
                InstrumentName = product?.ProductName ?? product?.InstrumentName ?? booking.SecurityName,
                InstrumentCode = product?.SecurityCode ?? booking.SecurityCode,
                Portfolio = CategoryLabel(booking.Portfolio_Type_Category),
                SubPortfolio = spName,
                Metadata = metadata,
                TotalFaceValue = Math.Round(TotalFaceOf(booking), 12),
                TotalBookValue = Math.Round(TotalBookOf(booking), 12),
                SettledFaceValue = Math.Round(SettledFaceOf(booking), 12),
                UnsettledFaceValue = Math.Round(PendingFaceOf(booking), 12),
                SettledBookValue = Math.Round(SettledBookOf(booking), 12),
                UnsettledBookValue = Math.Round(PendingBookOf(booking), 12),
                MarketValue = Math.Round(mv + PendingBookOf(booking), 12),
                CleanPrice = Math.Round(booking.Price, 12), // was 4
                DirtyPrice = Math.Round(booking.DirtyPrice, 12), // was 4
                AccruedInterest = Math.Round(booking.AccruedInterest, 12),
                UnrealizedPLOrOCI = Math.Round(unrealizedPnl, 12),
                PremiumDiscountRemaining = Math.Round(booking.Discount_Premium, 12),
                WeightedAverageEIR = Math.Round(booking.PortfolioEIR * 100m, 12), // ×100: fraction → percentage (see GetPortfolioDetail)
                WeightedAverageCost = WaPriceOf(booking),   // per-position: short shows its sale-price WA
                TradesPeriodCount = tradeCount,
                NextSettlementDue = nextSettlement,
                NextCouponDate = nextCoupon,
                MaturityCountdown = FormatTenor(booking.MaturityDate)
            };

            return new AppResponse<InstrumentDetailResponse>(response, "Instrument Detail");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 4 — Position Tab (purchase history)
        // GET v1/booking/instrument/{bookingId}/position
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<PositionTabResponse>> GetInstrumentPosition(
           Guid bookingId, int page, int pageSize,
            DateOnly? purchaseStartDate, DateOnly? purchaseEndDate,
            AppUser user)
        {
            // WeightedEIRComputation is the position's own EIR (booking.PortfolioEIR), not a
            // per-transaction figure — every purchase row on this position shares the same value.
            // Previously this returned t.CouponRate (the nominal coupon rate), which only happens
            // to equal the EIR for a bond bought exactly at par.
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            var positionEir = booking?.PortfolioEIR ?? 0m;

            var transactions = (await _repoSecurityTransaction.GetAsync(
                t => t.SecurityBookingId == bookingId
                  && (t.BookingTransactionType == BookingTransactionType.Buy
                   || t.TransactionType == BookingTransactionType.Buy)))
                .OrderByDescending(t => t.Created_At)
                .ToList();

            if (purchaseStartDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate >= purchaseStartDate.Value).ToList();
            if (purchaseEndDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate <= purchaseEndDate.Value).ToList();

            var total = transactions.Count;
            var paged = transactions.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            var number = total; // counting down from latest

            var rows = paged.Select((t, i) =>
            {
                var seq = total - ((page - 1) * pageSize) - i;
                return new PurchaseHistoryRow
                {
                    Purchase = $"Purchase History {seq}",
                    PurchaseBookValue = Math.Round(t.BookValue != 0 ? t.BookValue : t.Consideration, 12),
                    PurchaseDate = t.Created_At,
                    WeightedEIRComputation = Math.Round(positionEir * 100m, 12) // ×100: fraction → percentage (see GetPortfolioDetail)
                };
            }).ToList();

            return new AppResponse<PositionTabResponse>(new PositionTabResponse
            {
                Purchases = rows,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            }, "Purchase History");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 5 — Trades Tab
        // GET v1/booking/instrument/{bookingId}/trades
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<TradesTabResponse>> GetInstrumentTrades(
           Guid bookingId, int page, int pageSize, string? search,
            DateOnly? tradeStartDate, DateOnly? tradeEndDate,
            DateOnly? valueStartDate, DateOnly? valueEndDate,
            string? settlementStatus,
            AppUser user)
        {
            // The position's weighted-average cost is a booking-level figure; surface it on each
            // trade row so a trade is shown in the context of the position's blended cost.
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            var positionWac = booking != null ? WaPriceOf(booking) : 0m;

            var transactions = (await _repoSecurityTransaction.GetAsync(t => t.SecurityBookingId == bookingId && t.TransactionSplitType == SplitType.None))
                .OrderByDescending(t => t.Created_At)
                .ToList();

            if (!string.IsNullOrWhiteSpace(search))
                transactions = transactions.Where(t =>
                    (t.JournalPostingReference ?? string.Empty).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    (t.SecurityCode ?? string.Empty).Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();

            if (tradeStartDate.HasValue)
                transactions = transactions.Where(t => t.TradeDate >= tradeStartDate.Value).ToList();
            if (tradeEndDate.HasValue)
                transactions = transactions.Where(t => t.TradeDate <= tradeEndDate.Value).ToList();
            if (valueStartDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate >= valueStartDate.Value).ToList();
            if (valueEndDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate <= valueEndDate.Value).ToList();
            if (!string.IsNullOrWhiteSpace(settlementStatus))
                transactions = transactions.Where(t =>
                    t.SettlementStatus.ToString().Equals(settlementStatus, StringComparison.OrdinalIgnoreCase)).ToList();

            var total = transactions.Count;
            var paged = transactions.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            var rows = paged.Select(t =>
            {
                var isSell = t.BookingTransactionType == BookingTransactionType.Sell
                          || t.TradeDirection == TradeDirection.Sell;
                var fees = (t.FMDQCharge ?? 0) + (t.CustodyFee ?? 0) + (t.WithHoldingTax ?? 0) + (t.SecAndFMDQCharge ?? 0);
                var realPL = isSell ? t.Consideration - (Math.Abs(t.FaceValue) + t.Discount_Premium) : (decimal?)null;

                return new TradeRow
                {
                    TransactionId = t.Id,
                    TradeReference = t.JournalPostingReference ?? t.Id.ToString(),
                    TradeType = isSell ? "Sell" : t.BookingTransactionType.ToString(),
                    FaceValue = Math.Round(Math.Abs(t.FaceValue), 12),
                    ValueDate = t.ValueDate,
                    // t.Price is the clean price the trade was booked at (consistent across every
                    // booking pipeline). Was DirtyPrice - AccruedInterest, which only holds up when
                    // AccruedInterest is itself a price (the counterparty/general booking path).
                    // CASA customer trades (CustomerTradeService) store AccruedInterest as a MONEY
                    // amount (calc.CouponReceivable) instead, so that subtraction produced a huge
                    // negative "clean price" for every customer trade.
                    CleanPrice = Math.Round(t.Price, 12),
                    DirtyPrice = Math.Round(t.DirtyPrice, 12), // was 4
                    Yield = Math.Round(t.Yield, 12), // was 4
                    WeightedAverageCost = positionWac,
                    FeesChargesTaxes = Math.Round(fees, 12),
                    BookImpact = Math.Round(t.Position, 12),
                    RealizedPL = realPL.HasValue ? Math.Round(realPL.Value, 12) : null,
                    ApprovalStatus = t.IsCompleted ? "Approved" : "Pending",
                    PostingStatus = t.IsJournalPosted ? "Posted" : "Not Posted",
                    SettlementStatus = t.SettlementStatus == Domain.Common.SettlementStatus.UnSettled ? "Unsettled" : t.SettlementStatus.ToString(),
                    // The "Trade Date" column must show the trade's execution date and match the
                    // Trade Date filter above (which filters on t.TradeDate). It previously showed
                    // t.Created_At (the record-creation time), so a trade whose TradeDate was outside
                    // the filter range was hidden even though the displayed date looked in-range —
                    // making it vanish from Trades while still appearing in GL Entries / Audit
                    // (both of which filter and display the posting date, t.Created_At).
                    TradeDate = t.TradeDate.ToDateTime(TimeOnly.MinValue)
                };
            }).ToList();

            return new AppResponse<TradesTabResponse>(new TradesTabResponse
            {
                Trades = rows,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            }, "Trade History");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 6 — Valuation History Tab
        // GET v1/booking/instrument/{bookingId}/valuation-history
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<ValuationHistoryTabResponse>> GetInstrumentValuationHistory(
            Guid bookingId, int page, int pageSize, DateOnly? start, DateOnly? end, AppUser user)
        {
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            if (booking == null) throw new ValidationException("Booking not found.");

            var bv = BvOf(booking);

            // One MTM record per RevaluationDate the instrument was actually priced on (a price upload).
            var mtmByDate = ((await _repoMtmInstrument.GetAsync(m => m.InstrumentName == booking.SecurityName))
                    ?? new List<MarkToMarketInstrument>())
                .GroupBy(m => m.RevaluationDate)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.RevaluationDate).First());

            // The Valuation History is a per-DAY view, not a per-upload one: it must show every business day
            // in the window with its price status, so a day with NO price upload reads "No price updated"
            // (the MTM engine only values an instrument on days a price was uploaded — see the exact-date,
            // no-carry-forward policy — so an un-priced day simply produces no MTM record). Rows are newest
            // first, one per Mon–Fri in [start, end]; start defaults to the first priced date (else the
            // position's value date) and end to today.
            var endDate = end ?? DateOnly.FromDateTime(DateTime.Today);
            var startDate = start ?? (mtmByDate.Count > 0 ? mtmByDate.Keys.Min() : booking.ValueDate);
            // A position has no valuation before it exists: never render rows before the booking's value
            // date, even when the caller requests an earlier start — otherwise a brand-new instrument
            // backfills months of meaningless "No price updated" rows at the current book value.
            if (startDate < booking.ValueDate) startDate = booking.ValueDate;
            if (startDate > endDate) startDate = endDate;

            var days = new List<DateOnly>();
            for (var d = endDate; d >= startDate; d = d.AddDays(-1))
                if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday)
                    days.Add(d);

            var total = days.Count;
            var paged = days.Skip((page - 1) * pageSize).Take(pageSize);

            // Same cumulative formula as GetInstrumentDetail's card (fair value vs. cost basis), kept
            // consistent so the two views can never disagree for the same booking. Longs only — see the
            // card's comment on why shorts keep using the stored MtmAdjustmentAmount (a period delta).
            var costBasis = booking.FaceValue + booking.Premium - booking.Discount;
            var isLong = booking.FaceValue >= 0;
            var sortedPricedDates = mtmByDate.Keys.OrderBy(x => x).ToList();

            var rows = paged.Select(d =>
            {
                if (mtmByDate.TryGetValue(d, out var m) && m.NewPrice.HasValue)
                {
                    // Same fix as GetInstrumentDetail's MvOf-style lookup: prefer that day's quoted
                    // clean price over bv + movement, which double-counts once MTM has fair-valued
                    // BookValue for FVPL. m.NewPrice.HasValue is already guaranteed by the branch guard.
                    var hasValidPrice = m.NewPrice!.Value > 0;
                    var fairValue = hasValidPrice ? booking.FaceValue * m.NewPrice.Value / 100m : bv;
                    var unrealizedPnl = hasValidPrice && isLong ? fairValue - costBasis : m.MtmAdjustmentAmount;
                    return new ValuationHistoryRow
                    {
                        Date = d,
                        DailyPrice = m.NewPrice,
                        MarketValue = Math.Round(fairValue, 12),
                        PriceExceptionsLog = "Okay",
                        UnrealizedPLOrOCI = Math.Round(unrealizedPnl, 12)
                    };
                }

                // No price was uploaded for this day, so nothing was valued/posted — but the row must
                // still show that day's HISTORICAL value, not today's live booking state, which drifts
                // every time a later EOD run updates BookValue (the same past row would silently change
                // value on every reload). Forward-fill from the last actual priced day at or before this
                // one; before the instrument's first-ever price, the position simply sits at cost.
                if (isLong)
                {
                    var priorPriced = sortedPricedDates.Where(pd => pd <= d).ToList();
                    if (priorPriced.Count > 0 &&
                        mtmByDate.TryGetValue(priorPriced[^1], out var lastM) &&
                        lastM.NewPrice is decimal lp && lp > 0)
                    {
                        var fairValue = booking.FaceValue * lp / 100m;
                        return new ValuationHistoryRow
                        {
                            Date = d,
                            DailyPrice = null,
                            MarketValue = Math.Round(fairValue, 12),
                            PriceExceptionsLog = "No price updated",
                            UnrealizedPLOrOCI = Math.Round(fairValue - costBasis, 12)
                        };
                    }

                    return new ValuationHistoryRow
                    {
                        Date = d,
                        DailyPrice = null,
                        MarketValue = Math.Round(costBasis, 12),
                        PriceExceptionsLog = "No price updated",
                        UnrealizedPLOrOCI = 0m
                    };
                }

                return new ValuationHistoryRow
                {
                    Date = d,
                    DailyPrice = null,
                    MarketValue = Math.Round(bv, 12),
                    PriceExceptionsLog = "No price updated",
                    UnrealizedPLOrOCI = 0m
                };
            }).ToList();

            return new AppResponse<ValuationHistoryTabResponse>(new ValuationHistoryTabResponse
            {
                Records = rows,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            }, "Valuation History");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 7 — Cashflows Tab
        // GET v1/booking/instrument/{bookingId}/cashflows
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<CashflowsTabResponse>> GetInstrumentCashflows(Guid bookingId, int page, int pageSize,
            DateOnly? startDate, DateOnly? endDate,
            string? type,
            AppUser user)
        {
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            if (booking == null) throw new ValidationException("Booking not found.");

            // Payments per year: Annually=1, SemiAnnually=2, Monthly=12, Quarterly=4
            static decimal PaymentsPerYear(SecurityPurchaseIntervals freq) => freq switch
            {
                SecurityPurchaseIntervals.Monthly => 12m,
                SecurityPurchaseIntervals.Quaterly => 4m,
                SecurityPurchaseIntervals.SemiAnnually => 2m,
                _ => 1m
            };

            var coupons = (await _repoCouponSchedule.GetAsync(c => c.SecurityBookingId == bookingId))
                .Select(c => new CashflowRow
                {
                    Date = c.CouponDate,
                    Type = "Coupon Payment",
                    CashflowAmount = Math.Round(Math.Abs(booking.FaceValue) * (c.CouponRate / 100) / PaymentsPerYear(c.CouponFrequency), 12)
                }).ToList();

            // Add Principal Repayment at MaturityDate
            var principal = new CashflowRow
            {
                Date = booking.MaturityDate,
                Type = "Principal Repayment",
                CashflowAmount = Math.Round(Math.Abs(booking.FaceValue), 12)
            };

            var all = new List<CashflowRow> { principal };
            all.AddRange(coupons);
            all = all.OrderByDescending(c => c.Date).ToList();

            if (startDate.HasValue)
                all = all.Where(c => c.Date >= startDate.Value).ToList();
            if (endDate.HasValue)
                all = all.Where(c => c.Date <= endDate.Value).ToList();
            if (!string.IsNullOrWhiteSpace(type))
                all = all.Where(c => c.Type.Equals(type, StringComparison.OrdinalIgnoreCase)).ToList();

            var total = all.Count;
            var paged = all.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            return new AppResponse<CashflowsTabResponse>(new CashflowsTabResponse
            {
                Cashflows = paged,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            }, "Cashflows");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 8 — GL Entries Tab
        // GET v1/booking/instrument/{bookingId}/gl-entries
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<GLEntriesTabResponse>> GetInstrumentGLEntries(Guid bookingId, int page, int pageSize,
            string? eventFilter,
            DateOnly? valueStartDate, DateOnly? valueEndDate,
            DateOnly? transactionStartDate, DateOnly? transactionEndDate,
            AppUser user)
        {
            var booking = await _repo.GetBy(b => b.Id == bookingId);


            // Load GL account-name lookup — must match both Category AND Sub_Category (same
            // logic AccountEntry.Initialize uses) so the right account numbers are resolved.
            PortfolioCategory? pc = null;
            if (booking != null)
            {
                var glProduct = (await _repoProduct.GetAsync(p => p.Id == booking.ProductId)).FirstOrDefault();
                var sanitized = glProduct?.InstrumentName?.Replace(" ", "_");
                Security_Category? subCat = null;
                if (!string.IsNullOrEmpty(sanitized) && Enum.TryParse<Security_Category>(sanitized, out var parsedCat))
                    subCat = parsedCat;

                var pcs = subCat.HasValue
                    ? await _repoGLMapping.GetAsync(p => p.Category == booking.Portfolio_Type_Category && p.Sub_Category == subCat.Value)
                    : await _repoGLMapping.GetAsync(p => p.Category == booking.Portfolio_Type_Category);
                pc = pcs.FirstOrDefault();
            }
            var accountNames = BuildAccountNameLookup(pc);

            var transactions = (await _repoSecurityTransaction.GetAsync(t => t.SecurityBookingId == bookingId))
                .OrderByDescending(t => t.Created_At)
                .ToList();

            if (transactionStartDate.HasValue)
                transactions = transactions.Where(t => DateOnly.FromDateTime(t.Created_At) >= transactionStartDate.Value).ToList();
            if (transactionEndDate.HasValue)
                transactions = transactions.Where(t => DateOnly.FromDateTime(t.Created_At) <= transactionEndDate.Value).ToList();
            if (valueStartDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate >= valueStartDate.Value).ToList();
            if (valueEndDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate <= valueEndDate.Value).ToList();

            // Emit every debit entry as its own row and every credit entry as its own row.
            // This avoids null on either side when debit/credit counts differ.
            var allRows = new List<GLEntryRow>();
            foreach (var t in transactions)
            {
                var journal = TryParseJournal(t.JournalPayload);
                if (journal == null) continue;

                var eventLabel = TransactionEventLabel(t.BookingTransactionType);
                var maxLen = Math.Max(journal.debitEntries.Count, journal.creditEntries.Count);
                var txRef = t.JournalPostingReference ?? t.Id.ToString();

                // One row per debit entry
                foreach (var dr in journal.debitEntries)
                {
                    var name = accountNames.TryGetValue(dr.debitAccountNumber ?? string.Empty, out var n) ? n : dr.debitNarration;
                    allRows.Add(new GLEntryRow
                    {
                        Event = eventLabel,
                        TransactionDate = t.Created_At,
                        ValueDate = t.ValueDate,
                        TransactionId = txRef,
                        DebitEntry = new GLAccount { Name = name, AccountNumber = dr.debitAccountNumber ?? string.Empty },
                        DebitAmount = dr.debitAmount,
                        CreditEntry = null,
                        CreditAmount = 0
                    });
                }

                // One row per credit entry
                foreach (var cr in journal.creditEntries)
                {
                    var name = accountNames.TryGetValue(cr.creditAccountNumber ?? string.Empty, out var n) ? n : cr.creditNarration;
                    allRows.Add(new GLEntryRow
                    {
                        Event = eventLabel,
                        TransactionDate = t.Created_At,
                        ValueDate = t.ValueDate,
                        TransactionId = txRef,
                        DebitEntry = null,
                        DebitAmount = 0,
                        CreditEntry = new GLAccount { Name = name, AccountNumber = cr.creditAccountNumber ?? string.Empty },
                        CreditAmount = cr.creditAmount
                    });
                }
            }

            if (!string.IsNullOrWhiteSpace(eventFilter))
                allRows = allRows.Where(r =>
                    r.Event.Contains(eventFilter, StringComparison.OrdinalIgnoreCase)).ToList();

            var total = allRows.Count;
            var paged = allRows.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            return new AppResponse<GLEntriesTabResponse>(new GLEntriesTabResponse
            {
                Entries = paged,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            }, "GL Entries");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 9 — Audit Tab
        // GET v1/booking/instrument/{bookingId}/audit
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<AuditTabResponse>> GetInstrumentAudit(Guid bookingId, int page, int pageSize,
            DateOnly? postingStartDate, DateOnly? postingEndDate,
            DateOnly? valueStartDate, DateOnly? valueEndDate,
            AppUser user)
        {
            var transactions = (await _repoSecurityTransaction.GetAsync(t => t.SecurityBookingId == bookingId))
                .OrderByDescending(t => t.Created_At)
                .ToList();

            if (postingStartDate.HasValue)
                transactions = transactions.Where(t => DateOnly.FromDateTime(t.Created_At) >= postingStartDate.Value).ToList();
            if (postingEndDate.HasValue)
                transactions = transactions.Where(t => DateOnly.FromDateTime(t.Created_At) <= postingEndDate.Value).ToList();
            if (valueStartDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate >= valueStartDate.Value).ToList();
            if (valueEndDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate <= valueEndDate.Value).ToList();

            var rows = transactions.Select(t =>
            {
                var journal = TryParseJournal(t.JournalPayload);
                var isSell = t.BookingTransactionType == BookingTransactionType.Sell || t.TradeDirection == TradeDirection.Sell;
                // t.Narration holds the raw XML settlement instruction (SetSettlementNarration) and is not
                // for display. Prefer the journal's reconciliation remark; otherwise (e.g. an unsettled
                // trade with no journal yet) build a clean, human-readable narration.
                var narration = !string.IsNullOrWhiteSpace(journal?.reconciliationRemarks)
                    ? journal!.reconciliationRemarks
                    : $"{(isSell ? "Sell" : "Buy")} for {t.SecurityName}";
                var totalDebit = journal?.debitEntries.Sum(d => d.debitAmount) ?? 0;
                var totalCredit = journal?.creditEntries.Sum(c => c.creditAmount) ?? 0;

                return new AuditRow
                {
                    TransactionId = t.JournalPostingReference ?? t.Id.ToString(),
                    PostingDate = t.Created_At,
                    ValueDate = t.ValueDate,
                    Narration = narration,
                    RetrievalReferenceNumber = t.TransactionId ?? string.Empty,
                    DebitAmount = Math.Round(totalDebit, 12),
                    CreditAmount = Math.Round(totalCredit, 12)
                };
            }).ToList();

            var total = rows.Count;
            var paged = rows.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            return new AppResponse<AuditTabResponse>(new AuditTabResponse
            {
                Records = paged,
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            }, "Audit Trail");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 10 — Trade Details
        // GET v1/booking/trade/{transactionId}
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<TradeDetailsResponse>> GetTradeDetails(Guid transactionId, AppUser user)
        {
            var tx = await _repoSecurityTransaction.GetBy(t => t.Id == transactionId);
            if (tx == null) throw new ValidationException("Transaction not found.");

            var booking = await _repo.GetBy(b => b.Id == tx.SecurityBookingId);
            var product = booking != null
                ? (await _repoProduct.GetAsync(p => p.Id == booking.ProductId)).FirstOrDefault()
                : null;

            var spName = string.Empty;
            if (booking?.SubPortfolioId.HasValue == true)
            {
                var sp = (await _repoSubPortfolio.GetAsync(s => s.Id == booking.SubPortfolioId!.Value)).FirstOrDefault();
                spName = sp?.SubPortfolioName ?? booking.SubPortfolioName ?? string.Empty;
            }

            // Customer sub-account trades carry no SubPortfolioId — resolve customer-facing
            // Portfolio / Sub-Portfolio labels from CustomerPortfolio / SubAccount instead so this
            // endpoint reads correctly whether it is opened from the bank-category drilldown or the
            // customer sub-account drilldown (both call this same method by transactionId).
            var customerPortfolioName = string.Empty;
            var subAccountName = string.Empty;
            if (booking?.CustomerPortfolioId.HasValue == true)
            {
                var cp = await _repoCustomerPortfolio.GetBy(c => c.Id == booking.CustomerPortfolioId!.Value);
                if (cp != null)
                {
                    var fullName = $"{cp.FirstName} {cp.LastName}".Trim();
                    customerPortfolioName = !string.IsNullOrWhiteSpace(cp.AccountName) ? cp.AccountName : fullName;
                }
            }
            if (booking?.SubAccountId.HasValue == true)
            {
                var sa = await _repoSubAccount.GetBy(a => a.Id == booking.SubAccountId!.Value);
                subAccountName = sa?.Name ?? string.Empty;
            }
            // GL account-name lookup — match both Category AND Sub_Category (mirrors AccountEntry.Initialize)
            PortfolioCategory? pc = null;
            if (booking != null)
            {
                var sanitized = product?.InstrumentName?.Replace(" ", "_");
                Security_Category? subCat = null;
                if (!string.IsNullOrEmpty(sanitized) && Enum.TryParse<Security_Category>(sanitized, out var parsedCat))
                    subCat = parsedCat;

                var pcs = subCat.HasValue
                    ? await _repoGLMapping.GetAsync(p => p.Category == booking.Portfolio_Type_Category && p.Sub_Category == subCat.Value)
                    : await _repoGLMapping.GetAsync(p => p.Category == booking.Portfolio_Type_Category);
                pc = pcs.FirstOrDefault();
            }
            var accountNames = BuildAccountNameLookup(pc);

            // Status pipeline — the trade progresses Created → Approved → Posted → Settled. Return ONLY
            // the latest status reached (kept as a single-element array so the payload shape is unchanged).
            var pipeline = new List<string> { "Created" };
            if (tx.IsCompleted) pipeline.Add("Approved");
            if (tx.IsJournalPosted) pipeline.Add("Posted");
            if (tx.IsSettlementSuccessful || tx.SettlementStatus == SettlementStatus.Settled) pipeline.Add("Settled");
            pipeline = new List<string> { pipeline[^1] };  // latest status only

            // GL Posting (from JournalPayload)
            var glPosting = BuildGLPostingRows(tx.JournalPayload, tx.Created_At, accountNames, tx.JournalPostingReference);

            // For split-parent transactions (sale-into-short), the accounting entries live on the
            // child split transactions, not the parent. Combine long + short children if present.
            if (glPosting.Count == 0 && (tx.SplitLongTransactionId.HasValue || tx.SplitShortTransactionId.HasValue))
            {
                if (tx.SplitLongTransactionId.HasValue)
                {
                    var longTx = await _repoSecurityTransaction.GetBy(t => t.Id == tx.SplitLongTransactionId.Value);
                    if (longTx != null)
                        glPosting.AddRange(BuildGLPostingRows(longTx.JournalPayload, longTx.Created_At, accountNames, longTx.JournalPostingReference));
                }
                if (tx.SplitShortTransactionId.HasValue)
                {
                    var shortTx = await _repoSecurityTransaction.GetBy(t => t.Id == tx.SplitShortTransactionId.Value);
                    if (shortTx != null)
                        glPosting.AddRange(BuildGLPostingRows(shortTx.JournalPayload, shortTx.Created_At, accountNames, shortTx.JournalPostingReference));
                }
            }

            // Settlement Posting — from settlement-type sibling transactions
            var settlementTxs = booking != null
                ? (await _repoSecurityTransaction.GetAsync(t =>
                    t.SecurityBookingId == tx.SecurityBookingId
                 && t.BookingTransactionType == BookingTransactionType.Settlement)).ToList()
                : new List<SecurityTransaction>();

            var settlementPosting = settlementTxs
                           .SelectMany(st => BuildGLPostingRows(st.JournalPayload, st.Created_At, accountNames, st.JournalPostingReference))
                           .ToList();

            // Activity Log
            var activityLogs = new List<ActivityLogEntry>();
            if (booking != null)
            {
                var logResult = await _activitylogService.GetLogBySecurityBookingId(booking.Id);
                if (logResult?.Results != null)
                {
                    activityLogs = logResult.Results
                        .OrderBy(l => l.Created_At)
                        .Select(l => new ActivityLogEntry
                        {
                            Description = l.Description,
                            Timestamp = l.Created_At
                        }).ToList();
                }
            }

            var isSell = tx.BookingTransactionType == BookingTransactionType.Sell
                       || tx.TradeDirection == TradeDirection.Sell;
            var fees = (tx.FMDQCharge ?? 0) + (tx.CustodyFee ?? 0) + (tx.WithHoldingTax ?? 0) + (tx.SecAndFMDQCharge ?? 0);

            // Counterparty: prefer transaction-level field; fall back to booking.CounterPartyName
            var counterparty = isSell
                ? (tx.SellCounterParty ?? booking?.CounterPartyName ?? string.Empty)
                : (tx.BuyCounterParty ?? booking?.CounterPartyName ?? string.Empty);

            // Accrued-interest context: the purchased-interest AMOUNT (currency) and the number of days it
            // covers (last coupon before the value date → value date). tx.AccruedInterest is per-100 (price
            // points), consistent with DirtyPrice = CleanPrice + AccruedInterest, so the amount scales by face.
            var accruedInterestAmount = Math.Round(Math.Abs(tx.FaceValue) * (tx.AccruedInterest / 100m), 12);
            var daysAccrued = 0;
            if (product != null && booking?.ProductType == ProductType.InterestBearing
                && product.CouponFrequency.HasValue && product.MaturityDate > tx.ValueDate)
            {
                try
                {
                    var lastCoupon = CouponDates.COUPPCDCalc(tx.ValueDate, product.MaturityDate, (int)product.CouponFrequency.Value);
                    daysAccrued = Math.Max(0, tx.ValueDate.DayNumber - lastCoupon.DayNumber);
                }
                catch { daysAccrued = 0; }
            }

            // Weighted-average clean price of the position — the "carrying price" that produces the carrying cost.
            var carryingPrice = booking != null ? WaPriceOf(booking) : 0m;

            // Prefer the customer-facing portfolio name; fall back to the bank-category label for
            // non-customer (bank-category) trades, which carry no CustomerPortfolioId.
            var portfolioLabel = customerPortfolioName;
            if (string.IsNullOrEmpty(portfolioLabel))
                portfolioLabel = booking != null ? CategoryLabel(booking.Portfolio_Type_Category) : string.Empty;

            var response = new TradeDetailsResponse
            {
                TradeReference = tx.JournalPostingReference ?? tx.Id.ToString(),
                //TradeType = isSell ? "Sell" : "Buy",
                TradeType = tx.IsCasaCustomerTrade && tx.CustomerTransactionType.HasValue
                    ? (tx.CustomerTransactionType == BookingTransactionType.Sell ? "Sell" : "Buy")
                    : (isSell ? "Sell" : "Buy"),
                Instrument = product?.SecurityName ?? tx.SecurityName,
                Portfolio = portfolioLabel,
                SubPortfolio = !string.IsNullOrEmpty(subAccountName) ? subAccountName : spName,
                TradeDate = tx.Created_At,
                ValueDate = tx.ValueDate.ToDateTime(TimeOnly.MinValue),
                SettlementDate = tx.SettleDate,
                Counterparty = counterparty,
                FaceValue = Math.Round(Math.Abs(tx.FaceValue), 12),
                //DirtyPrice = Math.Round(tx.DirtyPrice, 12), // was 4  
                //CleanPrice = Math.Round(tx.Price, 12), // was 4        
                //WeightedAverageCost = booking != null ? WeightedAverageCostOf(new[] { booking }) : 0m,

                DirtyPrice = Math.Round(tx.DirtyPrice, 12),
                CleanPrice = Math.Round(tx.Price, 12),
                WeightedAverageCost = carryingPrice,
                CarryingPrice = carryingPrice,
                DaysAccrued = daysAccrued,
                AccruedInterest = accruedInterestAmount,

                Consideration = Math.Round(tx.Consideration, 12),
                ChargesTaxes = Math.Round(fees, 12),
                NetAmount = Math.Round(tx.Consideration - fees, 12),
                StatusPipeline = pipeline,
                GLPosting = glPosting,
                SettlementPosting = settlementPosting,
                ActivityLog = activityLogs
            };

            return new AppResponse<TradeDetailsResponse>(response, "Trade Details");
        }

        /// <summary>
        /// Expand a JournalPayload into GL posting rows.
        /// One row per debit entry, then one row per credit entry (no zip-pairing).
        /// Account names resolved from <paramref name="accountNames"/> lookup (falls back to narration).
        /// </summary>
        private static List<GLPostingRow> BuildGLPostingRows(
            string? payload,
            DateTime postingDate,
            Dictionary<string, string>? accountNames = null,
            string? postingReference = null)
        {
            var journal = TryParseJournal(payload);
            if (journal == null) return new List<GLPostingRow>();

            accountNames ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string ResolveName(string? accountNumber, string? narration)
            {
                if (!string.IsNullOrEmpty(accountNumber) && accountNames.TryGetValue(accountNumber, out var n)) return n;
                return narration ?? string.Empty;
            }

            var description = journal.reconciliationRemarks ?? string.Empty;
            var rows = new List<GLPostingRow>();

            foreach (var dr in journal.debitEntries)
            {
                rows.Add(new GLPostingRow
                {
                    PostingDate = postingDate,
                    PostingReference = postingReference ?? string.Empty,
                    DebitEntry = ResolveName(dr.debitAccountNumber, dr.debitNarration),
                    DebitAccountNumber = dr.debitAccountNumber ?? string.Empty,
                    DebitAmount = dr.debitAmount,
                    CreditEntry = string.Empty,
                    CreditAccountNumber = string.Empty,
                    CreditAmount = 0,
                    PostingDescription = description
                });
            }

            foreach (var cr in journal.creditEntries)
            {
                rows.Add(new GLPostingRow
                {
                    PostingDate = postingDate,
                    PostingReference = postingReference ?? string.Empty,
                    DebitEntry = string.Empty,
                    DebitAccountNumber = string.Empty,
                    DebitAmount = 0,
                    CreditEntry = ResolveName(cr.creditAccountNumber, cr.creditNarration),
                    CreditAccountNumber = cr.creditAccountNumber ?? string.Empty,
                    CreditAmount = cr.creditAmount,
                    PostingDescription = description
                });
            }

            return rows;
        }
    }
}

/*
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingService
    {
        // ─── Shared helpers ───────────────────────────────────────────────────

        /// <summary>Maps display string to Portfolio_Type_Category enum.</summary>
        private static Portfolio_Type_Category ParseCategory(string category) => category?.ToUpper() switch
        {
            "FVOCI" => Portfolio_Type_Category.FVOCI,
            "HTM"   => Portfolio_Type_Category.Amortized_Cost,
            _       => Portfolio_Type_Category.FVPL   // default FVPL
        };

        private static string CategoryLabel(Portfolio_Type_Category cat) => cat switch
        {
            Portfolio_Type_Category.FVOCI          => "FVOCI",
            Portfolio_Type_Category.Amortized_Cost => "HTM",
            _                                       => "FVPL"
        };

        private static string UnrealizedLabel(Portfolio_Type_Category cat) =>
            cat == Portfolio_Type_Category.FVOCI ? "Unrealized OCI" : "Unrealized P&L";

        private static string MaturityBucket(int days)
        {
            if (days <= 7)    return "0-7d";
            if (days <= 30)   return "8-30d";
            if (days <= 90)   return "31-90d";
            if (days <= 180)  return "91-180d";
            if (days <= 365)  return "181-365d";
            if (days <= 1095) return "1-3y";
            return "3y+";
        }

        private static string FormatTenor(int days)
        {
            if (days <= 0) return "Matured";
            if (days < 365) return $"{days} Days";
            var years = days / 365;
            var rem   = days % 365;
            return rem == 0 ? $"{years} Year{(years > 1 ? "s" : "")}"
                            : $"{years} Year{(years > 1 ? "s" : "")} {rem} Days";
        }

        private static string CountBasisDescription(CountBasis cb) => cb switch
        {
            CountBasis.Actual_Actual => "Actual/Actual",
            CountBasis.Actual_365   => "Actual/365",
            CountBasis.Thirty_360   => "30/360",
            CountBasis.Actual_360   => "Actual/360",
            _                       => cb.ToString()
        };

        private static string CouponFrequencyLabel(SecurityPurchaseIntervals? freq) => freq switch
        {
            SecurityPurchaseIntervals.Monthly       => "Monthly",
            SecurityPurchaseIntervals.Quaterly      => "Quarterly",
            SecurityPurchaseIntervals.SemiAnnually  => "Semi-Annually",
            SecurityPurchaseIntervals.Annually      => "Annually",
            _                                       => freq?.ToString() ?? "N/A"
        };

        /// <summary>
        /// Effective book value for a holding.
        /// BookValue is updated by the EIR engine; fall back to Consideration if not yet set.
        /// SettledBookValue / UnsettledBookValue DB columns are never written by the booking
        /// pipeline and are always 0 — never use them for BV calculations.
        /// </summary>
        private static decimal BvOf(SecurityBooking b) =>
            b.BookValue != 0 ? b.BookValue : b.Consideration;

        /// <summary>
        ///  /// Weighted-average cost (clean price per 100 face) over a set of holdings:
        /// Σ(BookValue) / Σ(FaceValue) × 100, restricted to long positions (FaceValue &gt; 0) so
        /// short positions (whose WAC is undefined) do not distort the average. Returns 0 when
        /// there is no long face. Rounded to 4 dp to match the other weighted-average figures.
        /// </summary>
        private static decimal WeightedAverageCostOf(IEnumerable<SecurityBooking> holdings)
        {
            var longs = holdings.Where(b => b.FaceValue > 0m);
            var face = longs.Sum(b => b.FaceValue);
            return face > 0m ? Math.Round(longs.Sum(BvOf) / face * 100m, 4) : 0m;
        }

        // ── Settled / pending / total face value ──────────────────────────────────
        // A consolidated position keeps its SETTLED quantity in FaceValue and its PENDING (unsettled)
        // quantity in UnsettledFaceValue — so a face display MUST combine both, else additional future
        // lots (which only grow UnsettledFaceValue) vanish from the position's face. These helpers give
        // one consistent split everywhere and also cover the still-fragmented discount path (a wholly
        // unsettled booking with UnsettledFaceValue == 0 whose whole FaceValue is pending).

        /// <summary>Settled face value: FaceValue holds the settled quantity (0 for a pending-only booking).</summary>
        private static decimal SettledFaceOf(SecurityBooking b) =>
            b.SettlementStatus == SettlementStatus.Settled ? b.FaceValue : 0m;

        /// <summary>Pending (unsettled) face value: the UnsettledFaceValue column, or a wholly-unsettled
        /// booking's FaceValue when the column is not populated (fragmented discount path).</summary>
        private static decimal PendingFaceOf(SecurityBooking b) =>
            b.UnsettledFaceValue > 0m
                ? b.UnsettledFaceValue
                : (b.SettlementStatus == SettlementStatus.UnSettled ? b.FaceValue : 0m);

        /// <summary>Total position face value = settled + pending.</summary>
        private static decimal TotalFaceOf(SecurityBooking b) => SettledFaceOf(b) + PendingFaceOf(b);

        /// <summary>
        /// Build a { accountNumber → accountName } lookup from the PortfolioCategory entity
        /// so GL entries show the human-readable account name instead of the raw narration.
        /// Falls back to narration text in the caller when an account number is not mapped.
        /// </summary>
        private static Dictionary<string, string> BuildAccountNameLookup(PortfolioCategory? pc)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (pc == null) return d;

            void Add(string? num, string? name)
            {
                if (!string.IsNullOrWhiteSpace(num) && !string.IsNullOrWhiteSpace(name))
                    d.TryAdd(num, name);
            }

            Add(pc.FaceValueAccount, pc.FaceValueAccountName);
            Add(pc.CouponRecievableAccount, pc.CouponRecievableAccountName);
            Add(pc.Discount_PremiumAccount, pc.Discount_PremiumAccountName);
            Add(pc.PremiumAccount, pc.PremiumAccountName);
            Add(pc.PorLAccount, pc.PorLAccountName);
            Add(pc.NewInvestmentAccount, pc.NewInvestmentAccountName);
            Add(pc.Mtm_Adjustment_Account, pc.Mtm_Adjustment_AccountName);
            Add(pc.CBN_NostroAccount, pc.CBN_NostroAccountName);
            Add(pc.ReserveAccount, pc.ReserveAccountName);
            Add(pc.InterestIncomeAccount, pc.InterestIncomeAccountName);
            Add(pc.InterestBearingNetSettlementAccount, pc.InterestBearingNetSettlementAccountName);
            Add(pc.DiscountNetSettlementAccount, pc.DiscountNetSettlementAccountName);
            Add(pc.InterestBearingConsiderationAccount, pc.InterestBearingConsiderationAccountName);
            Add(pc.DiscountConsiderationAccount, pc.DiscountConsiderationAccountName);
            Add(pc.ShortSaleHoldingAccount, pc.ShortSaleHoldingAccountName);
            Add(pc.ShortSaleFaceValueAccount, pc.ShortSaleFaceValueAccountName);
            Add(pc.InterestExpenseAccount, pc.InterestExpenseAccountName);
            Add(pc.AccruedInterestPayableAccount, pc.AccruedInterestPayableAccountName);

            return d;
        }

        /// <summary>
        /// Parse JournalPayload JSON safely; returns null on failure.
        /// </summary>
        private static JournalPostModel? TryParseJournal(string payload)
        {
            if (string.IsNullOrWhiteSpace(payload)) return null;
            try { return JsonSerializer.Deserialize<JournalPostModel>(payload, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
            catch { return null; }
        }

        private static string TransactionEventLabel(BookingTransactionType t) => t switch
        {
            BookingTransactionType.Buy            => "Purchase",
            BookingTransactionType.Sell           => "Sale",
            BookingTransactionType.DailyAccrual   => "Daily Accrual",
            BookingTransactionType.CouponPayment  => "Coupon Payment",
            BookingTransactionType.Settlement     => "Settlement",
            BookingTransactionType.ManualCorrection => "Amortisation",
            _                                     => t.ToString()
        };

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 1 — Portfolio Detail
        // GET v1/booking/portfolio/{category}
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<PortfolioDetailResponse>> GetPortfolioDetail(
            string categoryStr, int page, int pageSize, string? search,
            DateOnly? chartStart, DateOnly? chartEnd, AppUser user)
        {
            var cat = ParseCategory(categoryStr);
            var today = DateOnly.FromDateTime(DateTime.Today);

            // ── 1. Load all bookings for this portfolio category ──────────────
            var all = (await _repo.GetAllQueryable(null, null, null))
                .Where(b => b.Portfolio_Type_Category == cat)
                .ToList();

            var holdings = all
                .Where(b => b.BookingTransactionType != BookingTransactionType.ThirdParty
                         && b.BookingTransactionType != BookingTransactionType.SoloTrade
                         && b.BookingTransactionType != BookingTransactionType.Settlement
                         && b.BookingTransactionType != BookingTransactionType.Sell)
                .ToList();

            var sells = all
                .Where(b => b.BookingTransactionType == BookingTransactionType.Sell)
                .ToList();

            // Apply date filter by ValueDate across all data sections.
            if (chartStart.HasValue)
            {
                holdings = holdings.Where(b => b.ValueDate >= chartStart.Value).ToList();
                sells = sells.Where(b => b.ValueDate >= chartStart.Value).ToList();
            }
            if (chartEnd.HasValue)
            {
                holdings = holdings.Where(b => b.ValueDate <= chartEnd.Value).ToList();
                sells = sells.Where(b => b.ValueDate <= chartEnd.Value).ToList();
            }

            // ── 2. Balances ───────────────────────────────────────────────────
            // Note: MvOf is defined after mtmRecords are loaded (section 4b). We compute
            // market value totals after that. For now store BV and MTM sums used in Profitability.
            var totalBV = holdings.Sum(BvOf);
            var totalMtm = holdings.Sum(b => b.Mtm_Adjustment_Amount);
            var settledBV = holdings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(BvOf);
            var unsettBV = holdings.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(BvOf);

            // ── 3. Profitability ──────────────────────────────────────────────
            var realizedPL = sells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium));

            // Weighted Average EIR: Σ(BV × PortfolioEIR) / ΣBV
            var eirNum = holdings.Sum(b => b.PortfolioEIR * BvOf(b));
            var avgEIR = totalBV > 0 ? eirNum / totalBV : 0m;

            // Weighted Average Yield: from Product.CouponRate
            var holdingProductIds = holdings.Select(b => b.ProductId).Distinct().ToList();
            var holdingProducts = (await _repoProduct.GetAsync(p => holdingProductIds.Contains(p.Id)))
                .Where(p => p.CouponRate.HasValue && p.CouponRate.Value > 0)
                .ToDictionary(p => p.Id, p => p.CouponRate!.Value);

            var wayNum = holdings.Where(b => holdingProducts.ContainsKey(b.ProductId))
                                  .Sum(b => b.Position * holdingProducts[b.ProductId]);
            var wayDen = holdings.Where(b => holdingProducts.ContainsKey(b.ProductId) && b.Position > 0).Sum(b => b.Position);
            var avgWAY = wayDen > 0 ? wayNum / wayDen : 0m;

            var profitability = new PortfolioProfitability
            {
                UnrealizedPLOrOCI = Math.Round(totalMtm, 12),
                RealizedPL = Math.Round(realizedPL, 12),
                AccruedInterest = Math.Round(holdings.Sum(b => b.AccruedInterest), 12),
                PremiumDiscountRemaining = Math.Round(holdings.Sum(b => b.Discount_Premium), 12),
                WeightedAverageEIR = Math.Round(avgEIR, 4),
                WeightedAverageYield = Math.Round(avgWAY, 4),
                WeightedAverageCost = WeightedAverageCostOf(holdings)
            };

            // ── 4. Charts ─────────────────────────────────────────────────────

            // Load MTM records first so we can build the market-value helper used by all chart sections.
            var securityNames = holdings.Select(b => b.SecurityName).Distinct().ToList();
            var mtmRecords = (await _repoMtmInstrument.GetAsync(m => securityNames.Contains(m.InstrumentName))).ToList();

            // Latest quoted price per security (from all-time MTM records, unfiltered by chart period).
            // Market Value = FaceValue × QuotedPrice / 100 per booking; falls back to BvOf + MTM.
            var latestPriceMap = mtmRecords
                .Where(m => !string.IsNullOrEmpty(m.InstrumentName))
                .GroupBy(m => m.InstrumentName)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(m => m.RevaluationDate).First().NewPrice ?? 0m);

            decimal MvOf(SecurityBooking b) =>
                 !string.IsNullOrEmpty(b.SecurityName)
                    && latestPriceMap.TryGetValue(b.SecurityName, out var qp) && qp > 0
                    ? Math.Round(b.FaceValue * qp / 100m, 12)
                    : Math.Round(BvOf(b) + b.Mtm_Adjustment_Amount, 12);

            // Build Balances now that MvOf is available
            var balances = new PortfolioBalances
            {
                //TotalFaceValue = Math.Round(holdings.Sum(b => b.FaceValue), 12),
                TotalFaceValue = Math.Round(holdings.Sum(TotalFaceOf), 12),
                TotalBookValue = Math.Round(totalBV, 12),
                TotalMarketValue = Math.Round(holdings.Sum(b => MvOf(b)), 12),
                SettledBookValue = Math.Round(settledBV, 12),
                UnsettledBookValue = Math.Round(unsettBV, 12),
                SettledMarketValue = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => MvOf(b)), 12),
                UnsettledMarketValue = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(b => MvOf(b)), 12)
            };

            // 4a. Maturity Buckets
            var buckets = new[] { "0-7d", "8-30d", "31-90d", "91-180d", "181-365d", "1-3y", "3y+" };
            var bucketMap = holdings.GroupBy(b =>
            {
                var days = (b.MaturityDate.ToDateTime(TimeOnly.MinValue) - DateTime.Today).Days;
                return MaturityBucket(Math.Max(days, 0));
            }).ToDictionary(g => g.Key,
                            g => Math.Round(g.Sum(b => MvOf(b)), 12));

            var maturityBuckets = buckets.Select(b => new MaturityBucketData
            {
                Bucket = b,
                MarketValue = bucketMap.TryGetValue(b, out var v) ? v : 0m
            }).ToList();

            // 4b. P&L Movement Over Time (from MTM records, date-filtered)
            if (chartStart.HasValue)
                mtmRecords = mtmRecords.Where(m => m.RevaluationDate >= chartStart.Value).ToList();
            if (chartEnd.HasValue)
                mtmRecords = mtmRecords.Where(m => m.RevaluationDate <= chartEnd.Value).ToList();

            var plOverTime = mtmRecords
                .GroupBy(m => m.RevaluationDate)
                .OrderBy(g => g.Key)
                .Select(g => new PLMovementPoint
                {
                    Date = g.Key.ToString("dd/MM"),
                    PL = Math.Round(g.Sum(m => m.MtmAdjustmentAmount), 12)
                }).ToList();

            // 4c. Concentration by Issuer — uses date-filtered holdings already applied above
            var issuerScope = holdings;
         
            // Concentration by Issuer: (Fair Value or Carrying Amount of issuer assets) / Total × 100
            // Fair Value = FaceValue × QuotedPrice / 100 (or BvOf + MTM as fallback)
            var issuerTotal = issuerScope.Sum(b => MvOf(b));
            var concentration = issuerScope
                .Where(b => !string.IsNullOrEmpty(b.Issuer))
                .GroupBy(b => b.Issuer)
                .Select(g =>
                {
                    var val = Math.Round(g.Sum(b => MvOf(b)), 12);
                    return new IssuerConcentration
                    {
                        Issuer = g.Key,
                        Value = val,
                        Percentage = issuerTotal > 0 ? Math.Round(val / issuerTotal * 100, 2) : 0m
                    };
                })
                .OrderByDescending(i => i.Value)
                .ToList();
            // 4d. Holdings Allocation (IB vs Discount) — uses date-filtered holdings already applied above
            var ibValue = holdings.Where(b => b.ProductType == ProductType.InterestBearing).Sum(b => b.Position);
            var diValue = holdings.Where(b => b.ProductType == ProductType.NonInterestBearing).Sum(b => b.Position);
            var hTotal = ibValue + diValue;
            var holdingsAlloc = new HoldingsAllocationData
            {
                TotalValue = Math.Round(hTotal, 12),
                InterestBearingValue = Math.Round(ibValue, 12),
                DiscountInstrumentValue = Math.Round(diValue, 12),
                InterestBearingPercentage = hTotal > 0 ? Math.Round(ibValue / hTotal * 100, 2) : 0,
                DiscountInstrumentPercentage = hTotal > 0 ? Math.Round(diValue / hTotal * 100, 2) : 0
            };

            var charts = new PortfolioCharts
            {
                MaturityBuckets = maturityBuckets,
                PLMovementOverTime = plOverTime,
                ConcentrationByIssuer = concentration,
                HoldingsAllocation = holdingsAlloc
            };

            // ── 5. Sub-Portfolios table ───────────────────────────────────────
            var subPortfolioIds = holdings.Where(b => b.SubPortfolioId.HasValue)
                                          .Select(b => b.SubPortfolioId!.Value).Distinct().ToList();
            var subPortfolioEntities = (await _repoSubPortfolio.GetAsync(sp => subPortfolioIds.Contains(sp.Id)))
                .ToDictionary(sp => sp.Id, sp => sp);

            var subGroups = holdings.GroupBy(b => b.SubPortfolioId ?? Guid.Empty).ToList();

            var subRows = subGroups.Select(g =>
            {
                var spId = g.Key;
                var spEnt = spId != Guid.Empty && subPortfolioEntities.TryGetValue(spId, out var s) ? s : null;
                var items = g.ToList();

                var bv = items.Sum(BvOf);
                var mtm = items.Sum(b => b.Mtm_Adjustment_Amount);
                var sBV = items.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(BvOf);
                var uBV = items.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(BvOf);
                //var sFV = items.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => b.FaceValue);
                //var uFV = items.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(b => b.FaceValue);
                //var fv = items.Sum(b => b.FaceValue);
                var sFV = items.Sum(SettledFaceOf);
                var uFV = items.Sum(PendingFaceOf);
                var fv = items.Sum(TotalFaceOf);

                // Market value using FaceValue × QuotedPrice / 100 per booking
                var totalMV = items.Sum(b => MvOf(b));
                var sMV = items.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => MvOf(b));
                var uMV = items.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(b => MvOf(b));

                // Weighted EIR
                var eirN = items.Sum(b => b.PortfolioEIR * BvOf(b));
                var spEIR = bv > 0 ? eirN / bv : 0m;

                // Realized P&L for this sub-portfolio
                var spSells = sells.Where(b => b.SubPortfolioId == spId).ToList();
                var spRealized = spSells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium));

                // Unsettled trades count
                var unsettled = all.Count(b => b.SubPortfolioId == spId
                                            && b.SettlementStatus == SettlementStatus.UnSettled);

                // Last trade date
                var lastTrade = all.Where(b => b.SubPortfolioId == spId)
                                   .OrderByDescending(b => b.Updated_At)
                                   .FirstOrDefault()?.Updated_At;

                return new SubPortfolioRow
                {
                    SubPortfolioId = spId == Guid.Empty ? null : spId,
                    SubPortfolioName = spEnt?.SubPortfolioName ?? items.FirstOrDefault()?.SubPortfolioName ?? "Unassigned",
                    Currency = spEnt?.SubPortfolioCurrency ?? items.FirstOrDefault()?.Currency ?? "NGN",
                    FaceValue = new SutValue { Settled = Math.Round(sFV, 12), Unsettled = Math.Round(uFV, 12), Total = Math.Round(fv, 12) },
                    BookValue = new SutValue { Settled = Math.Round(sBV, 12), Unsettled = Math.Round(uBV, 12), Total = Math.Round(bv, 12) },
                    MarketValue = new SutValue { Settled = Math.Round(sMV, 12), Unsettled = Math.Round(uMV, 12), Total = Math.Round(totalMV, 12) },
                    UnrealizedPLOrOCI = Math.Round(mtm, 12),
                    RealizedPL = Math.Round(spRealized, 12),
                    AccruedInterest = Math.Round(items.Sum(b => b.AccruedInterest), 12),
                    PremiumDiscount = Math.Round(items.Sum(b => b.Discount_Premium), 12),
                    AverageEIRWeighted = Math.Round(spEIR, 4),
                    WeightedAverageCost = WeightedAverageCostOf(items),
                    InstrumentsCount = items.Select(b => b.ProductId).Distinct().Count(),
                    UnsettledTrades = unsettled,
                    LastTradeDate = lastTrade
                };
            });

            // Apply search filter on sub-portfolio name
            if (!string.IsNullOrWhiteSpace(search))
                subRows = subRows.Where(r => r.SubPortfolioName.Contains(search, StringComparison.OrdinalIgnoreCase));

            var subList = subRows.OrderByDescending(r => r.LastTradeDate).ToList();
            var totalSP = subList.Count;
            var pagedSP = subList.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            var response = new PortfolioDetailResponse
            {
                AsOfDate = DateTime.UtcNow,
                Category = CategoryLabel(cat),
                UnrealizedLabel = UnrealizedLabel(cat),
                Balances = balances,
                Profitability = profitability,
                Charts = charts,
                SubPortfolios = pagedSP,
                TotalSubPortfolioCount = totalSP,
                Page = page,
                PageSize = pageSize
            };

            return new AppResponse<PortfolioDetailResponse>(response, $"{CategoryLabel(cat)} Portfolio Detail");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 2 — Sub-Portfolio Detail
        // GET v1/booking/sub-portfolio/{subPortfolioId}
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<SubPortfolioDetailResponse>> GetSubPortfolioDetail(Guid subPortfolioId, int page, int pageSize, string? search, DateOnly? startDate, DateOnly? endDate, AppUser user)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            // ── 1. Load bookings ──────────────────────────────────────────────
            var all = (await _repo.GetAllQueryable(null, null, null))
                .Where(b => b.SubPortfolioId == subPortfolioId)
                .ToList();

            var holdings = all
                .Where(b => b.BookingTransactionType != BookingTransactionType.ThirdParty
                         && b.BookingTransactionType != BookingTransactionType.SoloTrade
                         && b.BookingTransactionType != BookingTransactionType.Settlement
                         && b.BookingTransactionType != BookingTransactionType.Sell)
                .ToList();

            var sells = all.Where(b => b.BookingTransactionType == BookingTransactionType.Sell).ToList();

            // Apply date filter by ValueDate across all data sections.
            if (startDate.HasValue)
            {
                holdings = holdings.Where(b => b.ValueDate >= startDate.Value).ToList();
                sells = sells.Where(b => b.ValueDate >= startDate.Value).ToList();
            }
            if (endDate.HasValue)
            {
                holdings = holdings.Where(b => b.ValueDate <= endDate.Value).ToList();
                sells = sells.Where(b => b.ValueDate <= endDate.Value).ToList();
            }

            // ── 2. Sub-portfolio entity ───────────────────────────────────────
            var spEnt = (await _repoSubPortfolio.GetAsync(sp => sp.Id == subPortfolioId)).FirstOrDefault();

            // ── 3. KPIs ───────────────────────────────────────────────────────
            var totalBV = holdings.Sum(BvOf);
            var totalMtm = holdings.Sum(b => b.Mtm_Adjustment_Amount);
            var eirNum   = holdings.Sum(b => b.PortfolioEIR * BvOf(b));
            var avgEIR   = totalBV > 0 ? eirNum / totalBV : 0m;
            var realizedPL = sells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium));

            // ── 4. Products lookup (for instrument metadata) ──────────────────
            var productIds = holdings.Select(b => b.ProductId).Distinct().ToList();
            var products   = (await _repoProduct.GetAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id, p => p);

            // ── 5. MTM records (latest per instrument for price status) ───────
            var secNames = holdings.Select(b => b.SecurityName).Distinct().ToList();
            var mtmLatest = (await _repoMtmInstrument.GetAsync(m => secNames.Contains(m.InstrumentName)))
                .GroupBy(m => m.InstrumentName)
                .ToDictionary(g => g.Key,
                              g => g.OrderByDescending(m => m.RevaluationDate).First());

            // ── 6. Instruments table — group by ProductId ─────────────────────
            var instrumentGroups = holdings.GroupBy(b => b.ProductId).ToList();

            var instrumentRows = instrumentGroups.Select(g =>
            {
                var sample  = g.OrderByDescending(b => b.Updated_At).First();
                products.TryGetValue(g.Key, out var prod);

                var bv    = g.Sum(BvOf);
                var mtm   = g.Sum(b => b.Mtm_Adjustment_Amount);
                var sBV = g.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(BvOf);
                var uBV = g.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(BvOf);
                //var sFV = g.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => b.FaceValue);
                //var uFV = g.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(b => b.FaceValue);
                //var fv    = g.Sum(b => b.FaceValue);
                var sFV = g.Sum(SettledFaceOf);
                var uFV = g.Sum(PendingFaceOf);
                var fv = g.Sum(TotalFaceOf);
                var sMV   = bv > 0 && sBV > 0 ? sBV + mtm * (sBV / bv) : sBV;
                var uMV   = bv > 0 && uBV > 0 ? uBV + mtm * (uBV / bv) : uBV;

                var iEirNum = g.Sum(b => b.PortfolioEIR * BvOf(b));
                var iEIR    = bv > 0 ? iEirNum / bv : 0m;

                var iSells   = sells.Where(b => b.ProductId == g.Key).ToList();
                var iRealPL  = iSells.Sum(b => b.Consideration - (Math.Abs(b.FaceValue) + b.Discount_Premium));

                var days = Math.Max(0, (sample.MaturityDate.ToDateTime(TimeOnly.MinValue) - DateTime.Today).Days);
                mtmLatest.TryGetValue(sample.SecurityName, out var latestMtm);

                return new InstrumentRow
                {
                    BookingId       = sample.Id,
                    InstrumentCode  = prod?.SecurityCode ?? sample.SecurityCode,
                    InstrumentName  = prod?.ProductName ?? prod?.InstrumentName ?? sample.SecurityName,
                    InstrumentType  = sample.ProductType == ProductType.InterestBearing ? "Interest Bearing" : "Discount",
                    Issuer          = prod?.Issuer ?? sample.Issuer ?? string.Empty,
                    Currency        = sample.Currency ?? prod?.Currency ?? "NGN",
                    MaturityDate    = sample.MaturityDate,
                    TenorRemaining  = FormatTenor(days),
                    CouponRate      = prod?.CouponRate,
                    FaceValue  = new SutValue { Settled = Math.Round(sFV, 12), Unsettled = Math.Round(uFV, 12), Total = Math.Round(fv, 12) },
                    BookValue  = new SutValue { Settled = Math.Round(sBV, 12), Unsettled = Math.Round(uBV, 12), Total = Math.Round(bv, 12) },
                    MarketValue= new SutValue { Settled = Math.Round(sMV, 12), Unsettled = Math.Round(uMV, 12), Total = Math.Round(bv+mtm, 12) },
                    CleanPrice      = Math.Round(sample.Price, 4),
                    DirtyPrice      = Math.Round(sample.DirtyPrice, 4),
                    UnrealizedPLOrOCI = Math.Round(mtm, 12),
                    RealizedPL        = Math.Round(iRealPL, 12),
                    AccruedInterest   = Math.Round(g.Sum(b => b.AccruedInterest), 12),
                    PremiumDiscount   = Math.Round(g.Sum(b => b.Discount_Premium), 12),
                    AverageEIRWeighted= Math.Round(iEIR, 4),
                    WeightedAverageCost = WeightedAverageCostOf(g),
                    LastPriceDate   = latestMtm?.RevaluationDate.ToDateTime(TimeOnly.MinValue),
                    PriceSourceStatus = latestMtm?.NewPrice.HasValue == true ? "Okay" : "Missing"
                };
            });

            if (!string.IsNullOrWhiteSpace(search))
                instrumentRows = instrumentRows.Where(r =>
                    r.InstrumentName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    r.InstrumentCode.Contains(search, StringComparison.OrdinalIgnoreCase));

            var instrList  = instrumentRows.OrderByDescending(r => r.MaturityDate).ToList();
            var totalInstr = instrList.Count;
            var pagedInstr = instrList.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            var cat = holdings.FirstOrDefault()?.Portfolio_Type_Category ?? Portfolio_Type_Category.FVPL;
            var response = new SubPortfolioDetailResponse
            {
                SubPortfolioId         = subPortfolioId,
                SubPortfolioName       = spEnt?.SubPortfolioName ?? holdings.FirstOrDefault()?.SubPortfolioName ?? "Unknown",
                AsOfDate               = DateTime.UtcNow,
                Portfolio              = CategoryLabel(cat),
                BaseCurrency           = spEnt?.SubPortfolioCurrency ?? holdings.FirstOrDefault()?.Currency ?? "NGN",
                //TotalFaceValue         = Math.Round(holdings.Sum(b => b.FaceValue), 12),
                TotalFaceValue = Math.Round(holdings.Sum(TotalFaceOf), 12),
                TotalBookValue         = Math.Round(totalBV, 12),
                TotalMarketValue       = Math.Round(totalBV + totalMtm, 12),
                //SettledFaceValue       = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(b => b.FaceValue), 12),
                ////UnsettledFaceValue     = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(b => b.FaceValue), 12),
                //// Pending = the consolidated pending column (interest-bearing) plus the whole face of
                //// any still-fragmented wholly-unsettled bookings (discount path). These never overlap:
                //// a consolidated pending-only booking has FaceValue 0, a fragmented one has UnsettledFaceValue 0.
                //UnsettledFaceValue = Math.Round(holdings.Sum(b => b.UnsettledFaceValue)
                //                            + holdings.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(b => b.FaceValue), 2),
                SettledFaceValue = Math.Round(holdings.Sum(SettledFaceOf), 12),
                UnsettledFaceValue = Math.Round(holdings.Sum(PendingFaceOf), 12),
                SettledBookValue       = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.Settled).Sum(BvOf), 12),
                UnsettledBookValue = Math.Round(holdings.Where(b => b.SettlementStatus == SettlementStatus.UnSettled).Sum(BvOf), 12),
                UnrealizedPLOrOCI      = Math.Round(totalMtm, 12),
                RealizedPL             = Math.Round(realizedPL, 12),
                AccruedInterest        = Math.Round(holdings.Sum(b => b.AccruedInterest), 12),
                PremiumDiscountRemaining= Math.Round(holdings.Sum(b => b.Discount_Premium), 12),
                WeightedAverageEIR     = Math.Round(avgEIR, 4),
                WeightedAverageCost    = WeightedAverageCostOf(holdings),
                InstrumentsCount       = totalInstr,
                UnsettledTrades        = all.Count(b => b.SettlementStatus == SettlementStatus.UnSettled),
                Instruments            = pagedInstr,
                TotalInstrumentCount   = totalInstr,
                Page                   = page,
                PageSize               = pageSize
            };

            return new AppResponse<SubPortfolioDetailResponse>(response, "Sub-Portfolio Detail");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 3 — Instrument Detail Header
        // GET v1/booking/instrument/{bookingId}
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<InstrumentDetailResponse>> GetInstrumentDetail(Guid bookingId, AppUser user)
        {
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            if (booking == null) throw new ValidationException("Booking not found.");

            var product = (await _repoProduct.GetAsync(p => p.Id == booking.ProductId)).FirstOrDefault();

            var spName = string.Empty;
            if (booking.SubPortfolioId.HasValue)
            {
                var sp = (await _repoSubPortfolio.GetAsync(s => s.Id == booking.SubPortfolioId.Value)).FirstOrDefault();
                spName = sp?.SubPortfolioName ?? booking.SubPortfolioName ?? string.Empty;
            }

            // Next coupon date
            var nextCoupon = (await _repoCouponSchedule.GetAsync(
                c => c.SecurityBookingId == bookingId && !c.IsProcessed && c.CouponDate >= DateOnly.FromDateTime(DateTime.Today)))
                .OrderBy(c => c.CouponDate)
                .FirstOrDefault()?.CouponDate;

            // Alternatively use Product.NextCouponDate if no schedule record
            if (!nextCoupon.HasValue && product?.NextCouponDate.HasValue == true)
                nextCoupon = product.NextCouponDate;

            // Next settlement due (nearest unsettled transaction)
            var nextSettlement = (await _repoSecurityTransaction.GetAsync(
                t => t.SecurityBookingId == bookingId && t.SettlementStatus == SettlementStatus.UnSettled))
                .OrderBy(t => t.ValueDate)
                .FirstOrDefault()?.ValueDate;

            // Trade count
            var tradeCount = (await _repoSecurityTransaction.GetAsync(t => t.SecurityBookingId == bookingId)).Count();

            var metadata = new InstrumentMetadata
            {
                InstrumentCode  = product?.SecurityCode  ?? booking.SecurityCode,
                Issuer          = product?.Issuer        ?? booking.Issuer ?? string.Empty,
                Type            = booking.ProductType == ProductType.InterestBearing ? "Interest Bearing" : "Discount",
                Currency        = product?.Currency      ?? booking.Currency ?? "NGN",
                IssueDate       = product?.IssueDate,
                MaturityDate    = booking.MaturityDate,
                CouponFrequency = CouponFrequencyLabel(product?.CouponFrequency),
                DayCountBasis   = product != null ? CountBasisDescription(product.CountBasis) : "N/A"
            };

            var bv = BvOf(booking);
            var mv  = bv + booking.Mtm_Adjustment_Amount;

            var response = new InstrumentDetailResponse
            {
                AsOfDate               = DateTime.UtcNow,
                InstrumentName         = product?.ProductName ?? product?.InstrumentName ?? booking.SecurityName,
                InstrumentCode         = product?.SecurityCode ?? booking.SecurityCode,
                Portfolio              = CategoryLabel(booking.Portfolio_Type_Category),
                SubPortfolio           = spName,
                Metadata               = metadata,
                //TotalFaceValue         = Math.Round(booking.FaceValue, 12),
                TotalFaceValue = Math.Round(TotalFaceOf(booking), 12),
                TotalBookValue         = Math.Round(bv, 12),
                //SettledFaceValue       = booking.ValueDate <= DateOnly.FromDateTime(DateTime.Today) ? Math.Round(booking.FaceValue, 12) : 0m,
                //UnsettledFaceValue     = booking.ValueDate > DateOnly.FromDateTime(DateTime.Today) ? Math.Round(booking.FaceValue, 12) : 0m,
                //SettledFaceValue = booking.SettlementStatus == SettlementStatus.Settled ? Math.Round(booking.FaceValue, 12) : 0m,
                //// Prefer the consolidated pending column; fall back to a wholly-unsettled booking's
                //// face (the still-fragmented discount path).
                //UnsettledFaceValue = booking.UnsettledFaceValue > 0m
                //                            ? Math.Round(booking.UnsettledFaceValue, 12)
                //                            : (booking.SettlementStatus == SettlementStatus.UnSettled ? Math.Round(booking.FaceValue, 12) : 0m),
                SettledFaceValue = Math.Round(SettledFaceOf(booking), 12),
                UnsettledFaceValue = Math.Round(PendingFaceOf(booking), 12),
                SettledBookValue       = booking.ValueDate <= DateOnly.FromDateTime(DateTime.Today) ? Math.Round(bv, 12) : 0m,
                UnsettledBookValue     = booking.ValueDate > DateOnly.FromDateTime(DateTime.Today) ? Math.Round(bv, 12) : 0m,
                MarketValue            = Math.Round(mv, 12),
                CleanPrice             = Math.Round(booking.Price, 4),
                DirtyPrice             = Math.Round(booking.DirtyPrice, 4),
                AccruedInterest        = Math.Round(booking.AccruedInterest, 12),
                UnrealizedPLOrOCI      = Math.Round(booking.Mtm_Adjustment_Amount, 12),
                PremiumDiscountRemaining= Math.Round(booking.Discount_Premium, 12),
                WeightedAverageEIR     = Math.Round(booking.PortfolioEIR, 4),
                WeightedAverageCost = WeightedAverageCostOf(new[] { booking }),
                TradesPeriodCount      = tradeCount,
                NextSettlementDue      = nextSettlement,
                NextCouponDate         = nextCoupon,
                MaturityCountdown      = FormatTenor(daysToMaturity)
            };

            return new AppResponse<InstrumentDetailResponse>(response, "Instrument Detail");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 4 — Position Tab (purchase history)
        // GET v1/booking/instrument/{bookingId}/position
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<PositionTabResponse>> GetInstrumentPosition(
           Guid bookingId, int page, int pageSize,
            DateOnly? purchaseStartDate, DateOnly? purchaseEndDate,
            AppUser user)
        {
            var transactions = (await _repoSecurityTransaction.GetAsync(
                t => t.SecurityBookingId == bookingId
                  && (t.BookingTransactionType == BookingTransactionType.Buy
                   || t.TransactionType == BookingTransactionType.Buy)))
                .OrderByDescending(t => t.Created_At)
                .ToList();

            if (purchaseStartDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate >= purchaseStartDate.Value).ToList();
            if (purchaseEndDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate <= purchaseEndDate.Value).ToList();

            var total  = transactions.Count;
            var paged  = transactions.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            var number = total; // counting down from latest

            var rows = paged.Select((t, i) =>
            {
                var seq = total - ((page - 1) * pageSize) - i;
                return new PurchaseHistoryRow
                {
                    Purchase              = $"Purchase History {seq}",
                    PurchaseBookValue     = Math.Round(t.BookValue != 0 ? t.BookValue : t.Consideration, 12),
                    PurchaseDate          = t.Created_At,
                    WeightedEIRComputation= Math.Round(t.CouponRate, 4)
                };
            }).ToList();

            return new AppResponse<PositionTabResponse>(new PositionTabResponse
            {
                Purchases  = rows,
                TotalCount = total,
                Page       = page,
                PageSize   = pageSize
            }, "Purchase History");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 5 — Trades Tab
        // GET v1/booking/instrument/{bookingId}/trades
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<TradesTabResponse>> GetInstrumentTrades(
           Guid bookingId, int page, int pageSize, string? search,
            DateOnly? tradeStartDate, DateOnly? tradeEndDate,
            DateOnly? valueStartDate, DateOnly? valueEndDate,
            string? settlementStatus,
            AppUser user)
        {
            // The position's weighted-average cost is a booking-level figure; surface it on each
            // trade row so a trade is shown in the context of the position's blended cost.
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            var positionWac = booking != null ? WaPriceOf(booking) : 0m;

            var transactions = (await _repoSecurityTransaction.GetAsync(t => t.SecurityBookingId == bookingId))
                .OrderByDescending(t => t.Created_At)
                .ToList();

            if (!string.IsNullOrWhiteSpace(search))
                transactions = transactions.Where(t =>
                    (t.JournalPostingReference ?? string.Empty).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    (t.SecurityCode ?? string.Empty).Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();

            if (tradeStartDate.HasValue)
                transactions = transactions.Where(t => t.TradeDate >= tradeStartDate.Value).ToList();
            if (tradeEndDate.HasValue)
                transactions = transactions.Where(t => t.TradeDate <= tradeEndDate.Value).ToList();
            if (valueStartDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate >= valueStartDate.Value).ToList();
            if (valueEndDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate <= valueEndDate.Value).ToList();
            if (!string.IsNullOrWhiteSpace(settlementStatus))
                transactions = transactions.Where(t =>
                    t.SettlementStatus.ToString().Equals(settlementStatus, StringComparison.OrdinalIgnoreCase)).ToList();

            var total = transactions.Count;
            var paged = transactions.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            var rows = paged.Select(t =>
            {
                var isSell = t.BookingTransactionType == BookingTransactionType.Sell
                          || t.TradeDirection == TradeDirection.Sell;
                var fees   = (t.FMDQCharge ?? 0) + (t.CustodyFee ?? 0) + (t.WithHoldingTax ?? 0) + (t.SecAndFMDQCharge ?? 0);
                var realPL = isSell ? t.Consideration - (Math.Abs(t.FaceValue) + t.Discount_Premium) : (decimal?)null;

                return new TradeRow
                {
                    TransactionId    = t.Id,
                    TradeReference   = t.JournalPostingReference ?? t.Id.ToString(),
                    TradeType        = isSell ? "Sell" : t.BookingTransactionType.ToString(),
                    FaceValue        = Math.Round(Math.Abs(t.FaceValue), 12),
                    ValueDate        = t.ValueDate,
                    CleanPrice       = Math.Round(t.DirtyPrice - t.AccruedInterest, 4),
                    DirtyPrice       = Math.Round(t.DirtyPrice, 4),
                    Yield            = Math.Round(t.Yield, 4),
                    WeightedAverageCost = positionWac,
                    FeesChargesTaxes = Math.Round(fees, 12),
                    BookImpact       = Math.Round(t.Position, 12),
                    RealizedPL       = realPL.HasValue ? Math.Round(realPL.Value, 12) : null,
                    ApprovalStatus   = t.IsCompleted ? "Approved" : "Pending",
                    PostingStatus    = t.IsJournalPosted ? "Posted" : "Not Posted",
                    SettlementStatus = t.SettlementStatus == Domain.Common.SettlementStatus.UnSettled ? "Unsettled" : t.SettlementStatus.ToString(),
                    TradeDate = t.TradeDate.ToDateTime(TimeOnly.MinValue)
                    //TradeDate = t.Created_At
                };
            }).ToList();

            return new AppResponse<TradesTabResponse>(new TradesTabResponse
            {
                Trades     = rows,
                TotalCount = total,
                Page       = page,
                PageSize   = pageSize
            }, "Trade History");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 6 — Valuation History Tab
        // GET v1/booking/instrument/{bookingId}/valuation-history
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<ValuationHistoryTabResponse>> GetInstrumentValuationHistory(
            Guid bookingId, int page, int pageSize, DateOnly? start, DateOnly? end, AppUser user)
        {
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            if (booking == null) throw new ValidationException("Booking not found.");

            var bv = BvOf(booking);

            var mtmRecords = (await _repoMtmInstrument.GetAsync(m => m.InstrumentName == booking.SecurityName))
                .OrderByDescending(m => m.RevaluationDate)
                .ToList();

            if (start.HasValue) mtmRecords = mtmRecords.Where(m => m.RevaluationDate >= start.Value).ToList();
            if (end.HasValue)   mtmRecords = mtmRecords.Where(m => m.RevaluationDate <= end.Value).ToList();

            var total = mtmRecords.Count;
            var paged = mtmRecords.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            var rows = paged.Select(m => new ValuationHistoryRow
            {
                Date              = m.RevaluationDate,
                DailyPrice        = m.NewPrice,
                MarketValue       = Math.Round(bv + m.MtmAdjustmentAmount, 12),
                PriceExceptionsLog= m.NewPrice.HasValue ? "Okay" : "Missing",
                UnrealizedPLOrOCI = Math.Round(m.MtmAdjustmentAmount, 12)
            }).ToList();

            return new AppResponse<ValuationHistoryTabResponse>(new ValuationHistoryTabResponse
            {
                Records    = rows,
                TotalCount = total,
                Page       = page,
                PageSize   = pageSize
            }, "Valuation History");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 7 — Cashflows Tab
        // GET v1/booking/instrument/{bookingId}/cashflows
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<CashflowsTabResponse>> GetInstrumentCashflows(Guid bookingId, int page, int pageSize,
            DateOnly? startDate, DateOnly? endDate,
            string? type,
            AppUser user)
        {
            var booking = await _repo.GetBy(b => b.Id == bookingId);
            if (booking == null) throw new ValidationException("Booking not found.");

            // Payments per year: Annually=1, SemiAnnually=2, Monthly=12, Quarterly=4
            static decimal PaymentsPerYear(SecurityPurchaseIntervals freq) => freq switch
            {
                SecurityPurchaseIntervals.Monthly      => 12m,
                SecurityPurchaseIntervals.Quaterly     => 4m,
                SecurityPurchaseIntervals.SemiAnnually => 2m,
                _                                      => 1m
            };

            var coupons = (await _repoCouponSchedule.GetAsync(c => c.SecurityBookingId == bookingId))
                .Select(c => new CashflowRow
                {
                    Date           = c.CouponDate,
                    Type           = "Coupon Payment",
                    CashflowAmount = Math.Round(Math.Abs(booking.FaceValue) * c.CouponRate / PaymentsPerYear(c.CouponFrequency), 12)
                }).ToList();

            // Add Principal Repayment at MaturityDate
            var principal = new CashflowRow
            {
                Date           = booking.MaturityDate,
                Type           = "Principal Repayment",
                CashflowAmount = Math.Round(Math.Abs(booking.FaceValue), 12)
            };

            var all = new List<CashflowRow> { principal };
            all.AddRange(coupons);
            all = all.OrderByDescending(c => c.Date).ToList();

            if (startDate.HasValue)
                all = all.Where(c => c.Date >= startDate.Value).ToList();
            if (endDate.HasValue)
                all = all.Where(c => c.Date <= endDate.Value).ToList();
            if (!string.IsNullOrWhiteSpace(type))
                all = all.Where(c => c.Type.Equals(type, StringComparison.OrdinalIgnoreCase)).ToList();

            var total = all.Count;
            var paged = all.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            return new AppResponse<CashflowsTabResponse>(new CashflowsTabResponse
            {
                Cashflows  = paged,
                TotalCount = total,
                Page       = page,
                PageSize   = pageSize
            }, "Cashflows");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 8 — GL Entries Tab
        // GET v1/booking/instrument/{bookingId}/gl-entries
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<GLEntriesTabResponse>> GetInstrumentGLEntries(Guid bookingId, int page, int pageSize,
            string? eventFilter,
            DateOnly? valueStartDate, DateOnly? valueEndDate,
            DateOnly? transactionStartDate, DateOnly? transactionEndDate,
            AppUser user)
        {
            var booking = await _repo.GetBy(b => b.Id == bookingId);


            // Load GL account-name lookup — must match both Category AND Sub_Category (same
            // logic AccountEntry.Initialize uses) so the right account numbers are resolved.
            PortfolioCategory? pc = null;
            if (booking != null)
            {
                var glProduct = (await _repoProduct.GetAsync(p => p.Id == booking.ProductId)).FirstOrDefault();
                var sanitized = glProduct?.InstrumentName?.Replace(" ", "_");
                Security_Category? subCat = null;
                if (!string.IsNullOrEmpty(sanitized) && Enum.TryParse<Security_Category>(sanitized, out var parsedCat))
                    subCat = parsedCat;

                var pcs = subCat.HasValue
                    ? await _repoGLMapping.GetAsync(p => p.Category == booking.Portfolio_Type_Category && p.Sub_Category == subCat.Value)
                    : await _repoGLMapping.GetAsync(p => p.Category == booking.Portfolio_Type_Category);
                pc = pcs.FirstOrDefault();
            }
            var accountNames = BuildAccountNameLookup(pc);

            var transactions = (await _repoSecurityTransaction.GetAsync(t => t.SecurityBookingId == bookingId))
                .OrderByDescending(t => t.Created_At)
                .ToList();

            if (transactionStartDate.HasValue)
                transactions = transactions.Where(t => DateOnly.FromDateTime(t.Created_At) >= transactionStartDate.Value).ToList();
            if (transactionEndDate.HasValue)
                transactions = transactions.Where(t => DateOnly.FromDateTime(t.Created_At) <= transactionEndDate.Value).ToList();
            if (valueStartDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate >= valueStartDate.Value).ToList();
            if (valueEndDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate <= valueEndDate.Value).ToList();

            // Emit every debit entry as its own row and every credit entry as its own row.
            // This avoids null on either side when debit/credit counts differ.
            var allRows = new List<GLEntryRow>();
            foreach (var t in transactions)
            {
                var journal = TryParseJournal(t.JournalPayload);
                if (journal == null) continue;

                var eventLabel = TransactionEventLabel(t.BookingTransactionType);
                var maxLen     = Math.Max(journal.debitEntries.Count, journal.creditEntries.Count);
                var txRef = t.JournalPostingReference ?? t.Id.ToString();

                // One row per debit entry
                foreach (var dr in journal.debitEntries)
                {
                    var name = accountNames.TryGetValue(dr.debitAccountNumber ?? string.Empty, out var n) ? n : dr.debitNarration;
                    allRows.Add(new GLEntryRow
                    {
                        Event = eventLabel,
                        TransactionDate = t.Created_At,
                        ValueDate = t.ValueDate,
                        TransactionId = txRef,
                        DebitEntry = new GLAccount { Name = name, AccountNumber = dr.debitAccountNumber ?? string.Empty },
                        DebitAmount = dr.debitAmount,
                        CreditEntry = null,
                        CreditAmount = 0
                    });
                }

                // One row per credit entry
                foreach (var cr in journal.creditEntries)
                {
                    var name = accountNames.TryGetValue(cr.creditAccountNumber ?? string.Empty, out var n) ? n : cr.creditNarration;
                    allRows.Add(new GLEntryRow
                    {
                        Event = eventLabel,
                        TransactionDate = t.Created_At,
                        ValueDate = t.ValueDate,
                        TransactionId = txRef,
                        DebitEntry = null,
                        DebitAmount = 0,
                        CreditEntry = new GLAccount { Name = name, AccountNumber = cr.creditAccountNumber ?? string.Empty },
                        CreditAmount = cr.creditAmount
                    });
                }
            }

            if (!string.IsNullOrWhiteSpace(eventFilter))
                allRows = allRows.Where(r =>
                    r.Event.Contains(eventFilter, StringComparison.OrdinalIgnoreCase)).ToList();

            var total = allRows.Count;
            var paged = allRows.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            return new AppResponse<GLEntriesTabResponse>(new GLEntriesTabResponse
            {
                Entries    = paged,
                TotalCount = total,
                Page       = page,
                PageSize   = pageSize
            }, "GL Entries");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 9 — Audit Tab
        // GET v1/booking/instrument/{bookingId}/audit
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<AuditTabResponse>> GetInstrumentAudit(Guid bookingId, int page, int pageSize,
            DateOnly? postingStartDate, DateOnly? postingEndDate,
            DateOnly? valueStartDate, DateOnly? valueEndDate,
            AppUser user)
        {
            var transactions = (await _repoSecurityTransaction.GetAsync(t => t.SecurityBookingId == bookingId))
                .OrderByDescending(t => t.Created_At)
                .ToList();

            if (postingStartDate.HasValue)
                transactions = transactions.Where(t => DateOnly.FromDateTime(t.Created_At) >= postingStartDate.Value).ToList();
            if (postingEndDate.HasValue)
                transactions = transactions.Where(t => DateOnly.FromDateTime(t.Created_At) <= postingEndDate.Value).ToList();
            if (valueStartDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate >= valueStartDate.Value).ToList();
            if (valueEndDate.HasValue)
                transactions = transactions.Where(t => t.ValueDate <= valueEndDate.Value).ToList();

            var rows = transactions.Select(t =>
            {
                var journal = TryParseJournal(t.JournalPayload);
                var narration    = journal?.reconciliationRemarks ?? t.Narration ?? string.Empty;
                var totalDebit   = journal?.debitEntries.Sum(d  => d.debitAmount)  ?? 0;
                var totalCredit  = journal?.creditEntries.Sum(c => c.creditAmount) ?? 0;

                return new AuditRow
                {
                    TransactionId             = t.JournalPostingReference ?? t.Id.ToString(),
                    PostingDate               = t.Created_At,
                    ValueDate                 = t.ValueDate,
                    Narration                 = narration,
                    RetrievalReferenceNumber  = t.TransactionId ?? string.Empty,
                    DebitAmount               = Math.Round(totalDebit, 12),
                    CreditAmount              = Math.Round(totalCredit, 12)
                };
            }).ToList();

            var total = rows.Count;
            var paged = rows.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            return new AppResponse<AuditTabResponse>(new AuditTabResponse
            {
                Records    = paged,
                TotalCount = total,
                Page       = page,
                PageSize   = pageSize
            }, "Audit Trail");
        }

        // ══════════════════════════════════════════════════════════════════════
        // ENDPOINT 10 — Trade Details
        // GET v1/booking/trade/{transactionId}
        // ══════════════════════════════════════════════════════════════════════

        public async Task<AppResponse<TradeDetailsResponse>> GetTradeDetails(Guid transactionId, AppUser user)
        {
            var tx = await _repoSecurityTransaction.GetBy(t => t.Id == transactionId);
            if (tx == null) throw new ValidationException("Transaction not found.");

            var booking = await _repo.GetBy(b => b.Id == tx.SecurityBookingId);
            var product = booking != null
                ? (await _repoProduct.GetAsync(p => p.Id == booking.ProductId)).FirstOrDefault()
                : null;

            var spName = string.Empty;
            if (booking?.SubPortfolioId.HasValue == true)
            {
                var sp = (await _repoSubPortfolio.GetAsync(s => s.Id == booking.SubPortfolioId!.Value)).FirstOrDefault();
                spName = sp?.SubPortfolioName ?? booking.SubPortfolioName ?? string.Empty;
            }
            // GL account-name lookup — match both Category AND Sub_Category (mirrors AccountEntry.Initialize)
            PortfolioCategory? pc = null;
            if (booking != null)
            {
                var sanitized = product?.InstrumentName?.Replace(" ", "_");
                Security_Category? subCat = null;
                if (!string.IsNullOrEmpty(sanitized) && Enum.TryParse<Security_Category>(sanitized, out var parsedCat))
                    subCat = parsedCat;

                var pcs = subCat.HasValue
                    ? await _repoGLMapping.GetAsync(p => p.Category == booking.Portfolio_Type_Category && p.Sub_Category == subCat.Value)
                    : await _repoGLMapping.GetAsync(p => p.Category == booking.Portfolio_Type_Category);
                pc = pcs.FirstOrDefault();
            }
            var accountNames = BuildAccountNameLookup(pc);

            // Status pipeline
            var pipeline = new List<string> { "Created" };
            if (tx.IsCompleted)     pipeline.Add("Approved");
            if (tx.IsJournalPosted) pipeline.Add("Posted");
            if (tx.IsSettlementSuccessful || tx.SettlementStatus == SettlementStatus.Settled) pipeline.Add("Settled");

            // GL Posting (from JournalPayload)
            var glPosting = BuildGLPostingRows(tx.JournalPayload, tx.Created_At, accountNames, tx.JournalPostingReference);

            // For split-parent transactions (sale-into-short), the accounting entries live on the
            // child split transactions, not the parent. Combine long + short children if present.
            if (glPosting.Count == 0 && (tx.SplitLongTransactionId.HasValue || tx.SplitShortTransactionId.HasValue))
            {
                if (tx.SplitLongTransactionId.HasValue)
                {
                    var longTx = await _repoSecurityTransaction.GetBy(t => t.Id == tx.SplitLongTransactionId.Value);
                    if (longTx != null)
                        glPosting.AddRange(BuildGLPostingRows(longTx.JournalPayload, longTx.Created_At, accountNames, longTx.JournalPostingReference));
                }
                if (tx.SplitShortTransactionId.HasValue)
                {
                    var shortTx = await _repoSecurityTransaction.GetBy(t => t.Id == tx.SplitShortTransactionId.Value);
                    if (shortTx != null)
                        glPosting.AddRange(BuildGLPostingRows(shortTx.JournalPayload, shortTx.Created_At, accountNames, shortTx.JournalPostingReference));
                }
            }

            // Settlement Posting — from settlement-type sibling transactions
            var settlementTxs = booking != null
                ? (await _repoSecurityTransaction.GetAsync(t =>
                    t.SecurityBookingId == tx.SecurityBookingId
                 && t.BookingTransactionType == BookingTransactionType.Settlement)).ToList()
                : new List<SecurityTransaction>();
            
            var settlementPosting = settlementTxs
                           .SelectMany(st => BuildGLPostingRows(st.JournalPayload, st.Created_At, accountNames, st.JournalPostingReference))
                           .ToList();

            // Activity Log
            var activityLogs = new List<ActivityLogEntry>();
            if (booking != null)
            {
                var logResult = await _activitylogService.GetLogBySecurityBookingId(booking.Id);
                if (logResult?.Results != null)
                {
                    activityLogs = logResult.Results
                        .OrderBy(l => l.Created_At)
                        .Select(l => new ActivityLogEntry
                        {
                            Description = l.Description,
                            Timestamp   = l.Created_At
                        }).ToList();
                }
            }

            var isSell  = tx.BookingTransactionType == BookingTransactionType.Sell
                       || tx.TradeDirection == TradeDirection.Sell;
            var fees    = (tx.FMDQCharge ?? 0) + (tx.CustodyFee ?? 0) + (tx.WithHoldingTax ?? 0) + (tx.SecAndFMDQCharge ?? 0);

            // Counterparty: prefer transaction-level field; fall back to booking.CounterPartyName
            var counterparty = isSell
                ? (tx.SellCounterParty ?? booking?.CounterPartyName ?? string.Empty)
                : (tx.BuyCounterParty ?? booking?.CounterPartyName ?? string.Empty);

            var response = new TradeDetailsResponse
            {
                TradeReference   = tx.JournalPostingReference ?? tx.Id.ToString(),
                TradeType        = isSell ? "Sell" : "Buy",
                Instrument       = product?.SecurityName ?? tx.SecurityName,
                Portfolio        = booking != null ? CategoryLabel(booking.Portfolio_Type_Category) : string.Empty,
                SubPortfolio     = spName,
                TradeDate        = tx.Created_At,
                ValueDate        = tx.ValueDate.ToDateTime(TimeOnly.MinValue),
                SettlementDate   = tx.SettleDate,
                Counterparty     = counterparty,
                FaceValue        = Math.Round(Math.Abs(tx.FaceValue), 12),
                Price            = Math.Round(tx.DirtyPrice, 4),
                WeightedAverageCost = booking != null ? WeightedAverageCostOf(new[] { booking }) : 0m,
                Consideration    = Math.Round(tx.Consideration, 12),
                ChargesTaxes     = Math.Round(fees, 12),
                NetAmount        = Math.Round(tx.Consideration - fees, 12),
                StatusPipeline   = pipeline,
                GLPosting        = glPosting,
                SettlementPosting= settlementPosting,
                ActivityLog      = activityLogs
            };

            return new AppResponse<TradeDetailsResponse>(response, "Trade Details");
        }

        /// <summary>
        /// Expand a JournalPayload into GL posting rows.
        /// One row per debit entry, then one row per credit entry (no zip-pairing).
        /// Account names resolved from <paramref name="accountNames"/> lookup (falls back to narration).
        /// </summary>
        private static List<GLPostingRow> BuildGLPostingRows(
            string? payload,
            DateTime postingDate,
            Dictionary<string, string>? accountNames = null,
            string? postingReference = null)
        {
            var journal = TryParseJournal(payload);
            if (journal == null) return new List<GLPostingRow>();

            accountNames ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string ResolveName(string? accountNumber, string? narration)
            {
                if (!string.IsNullOrEmpty(accountNumber) && accountNames.TryGetValue(accountNumber, out var n)) return n;
                return narration ?? string.Empty;
            }

            var description = journal.reconciliationRemarks ?? string.Empty;
            var rows = new List<GLPostingRow>();

            foreach (var dr in journal.debitEntries)
            {
                rows.Add(new GLPostingRow
                {
                    PostingDate = postingDate,
                    PostingReference = postingReference ?? string.Empty,
                    DebitEntry = ResolveName(dr.debitAccountNumber, dr.debitNarration),
                    DebitAccountNumber = dr.debitAccountNumber ?? string.Empty,
                    DebitAmount = dr.debitAmount,
                    CreditEntry = string.Empty,
                    CreditAccountNumber = string.Empty,
                    CreditAmount = 0,
                    PostingDescription = description
                });
            }

            foreach (var cr in journal.creditEntries)
            {
                rows.Add(new GLPostingRow
                {
                    PostingDate = postingDate,
                    PostingReference = postingReference ?? string.Empty,
                    DebitEntry = string.Empty,
                    DebitAccountNumber = string.Empty,
                    DebitAmount = 0,
                    CreditEntry = ResolveName(cr.creditAccountNumber, cr.creditNarration),
                    CreditAccountNumber = cr.creditAccountNumber ?? string.Empty,
                    CreditAmount = cr.creditAmount,
                    PostingDescription = description
                });
            }

            return rows;
        }
    }
}
*/
