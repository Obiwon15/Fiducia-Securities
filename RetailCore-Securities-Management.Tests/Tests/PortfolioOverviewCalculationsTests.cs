using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Behavioural unit tests for the Portfolio Overview dashboard calculations
    /// (GET v1/booking/overview → SecurityBookingService.GetPortfolioOverview).
    ///
    /// The real service logic is exercised end-to-end; only the three repository
    /// boundaries it touches are mocked (SecurityBooking, SubPortfolio,
    /// MarkToMarketInstrument). Assertions target the produced figures and the
    /// cross-section consistency rules the dashboard must uphold, not line execution.
    ///
    /// Covered: transaction-type scoping, holding vs realized classification (open
    /// shorts vs closed sells), date filtering, the Bank Position cards, Bank Wide
    /// aggregates, Holdings Allocation and Trading Activity pies, the Portfolio
    /// Summary table (settled/unsettled splits, weighted EIR, weighted-average cost,
    /// realized P&L), the P&L-movement chart, OCI movement, the division-by-zero
    /// guards and the empty-portfolio path.
    /// </summary>
    public class PortfolioOverviewCalculationsTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();

        private readonly Mock<IGenericRepository<SecurityTransaction>> _txnRepo = new();
        private readonly Mock<IGenericRepository<SecurityValuationEodEntry>> _valuationRepo = new();

        private readonly List<SecurityBooking> _bookings = new();
        private readonly List<SubPortfolio> _subPortfolios = new();
        private readonly List<MarkToMarketInstrument> _mtmRecords = new();
        private readonly List<SecurityTransaction> _transactions = new();
        private readonly List<SecurityValuationEodEntry> _valuationEntries = new();

        public PortfolioOverviewCalculationsTests()
        {
            _bookingRepo
                .Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SecurityBooking, bool>>>(),
                    It.IsAny<Func<IQueryable<SecurityBooking>, IOrderedQueryable<SecurityBooking>>>(),
                    It.IsAny<Expression<Func<SecurityBooking, object>>[]>()))
                .ReturnsAsync(() => _bookings.AsQueryable());

            // Apply the caller's actual predicate so the !Deleted filter is exercised.
            _subPortfolioRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SubPortfolio, bool>>>()))
                .ReturnsAsync((Expression<Func<SubPortfolio, bool>> pred) =>
                    _subPortfolios.Where(pred.Compile()).ToList());

            _mtmRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync((Expression<Func<MarkToMarketInstrument, bool>> pred) =>
                    _mtmRecords.Where(pred.Compile()).ToList());

            _txnRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> pred) =>
                    _transactions.Where(pred.Compile()).ToList());

            _valuationRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityValuationEodEntry, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityValuationEodEntry, bool>> pred) =>
                    _valuationEntries.Where(pred.Compile()).ToList());
        }

        // ════════════════════════════════════════════════════════════════════
        // Test object builders
        // ════════════════════════════════════════════════════════════════════

        private SecurityBooking Booking(
            Portfolio_Type_Category category = Portfolio_Type_Category.FVPL,
            BookingTransactionType type = BookingTransactionType.Buy,
            decimal faceValue = 0m,
            decimal bookValue = 0m,
            decimal consideration = 0m,
            decimal mtm = 0m,
            decimal accrued = 0m,
            decimal discountPremium = 0m,
            decimal eir = 0m,
            decimal position = 0m,
            decimal unsettledFace = 0m,
            decimal unsettledBook = 0m,
            SettlementStatus settlement = SettlementStatus.Settled,
            ProductType productType = ProductType.InterestBearing,
            string securityName = "SEC",
            Guid? productId = null,
            DateOnly? valueDate = null,
            MaturityProcessingStatus maturityProcessingStatus = MaturityProcessingStatus.Pending,
            decimal? weightedAverage = null)
        {
            var b = new SecurityBooking
            {
                ProductId = productId ?? Guid.NewGuid(),
                SecurityName = securityName,
                Portfolio_Type_Category = category,
                BookingTransactionType = type,
                FaceValue = faceValue,
                BookValue = bookValue,
                Consideration = consideration,
                Mtm_Adjustment_Amount = mtm,
                AccruedInterest = accrued,
                Discount_Premium = discountPremium,
                PortfolioEIR = eir,
                Position = position,
                UnsettledFaceValue = unsettledFace,
                UnsettledBookValue = unsettledBook,
                SettlementStatus = settlement,
                ProductType = productType,
                ValueDate = valueDate ?? new DateOnly(2026, 6, 15),
                MaturityProcessingStatus = maturityProcessingStatus,
                // Mirrors PortFolioBalancing.CalculateWeightedAveragePrice / SettlementProcessor.
                // RecalculateHoldingState: WeightedAverage is set from BookValue/FaceValue at trade time
                // and is thereafter immune to MTM overwriting BookValue. Defaulting it here to the same
                // ratio keeps every existing fixture self-consistent; pass weightedAverage explicitly to
                // model a booking whose cost basis has since diverged from a (post-MTM) BookValue.
                WeightedAverage = weightedAverage ?? (faceValue != 0m ? bookValue / faceValue * 100m : 0m),
            };
            _bookings.Add(b);
            return b;
        }

        private void Sub(Portfolio_Type_Category cat, bool deleted = false)
            => _subPortfolios.Add(new SubPortfolio { PortfolioCategory = cat, Deleted = deleted });

        private void Mtm(string name, DateOnly date, decimal amount)
            => _mtmRecords.Add(new MarkToMarketInstrument
            {
                InstrumentName = name,
                RevaluationDate = date,
                MtmAdjustmentAmount = amount
            });

        // The P&L-Movement chart and OCI movement now read the authoritative per-booking EOD valuation
        // entries (SecurityValuationEodEntry), not the MarkToMarketInstrument records.
        private void Valuation(string securityName, DateOnly businessDate, decimal movement,
            Portfolio_Type_Category category = Portfolio_Type_Category.FVPL)
            => _valuationEntries.Add(new SecurityValuationEodEntry
            {
                SecurityName = securityName,
                BusinessDate = businessDate,
                MovementAmount = movement,
                PortfolioCategory = category
            });

        private static SecurityStatsFilter Filter(DateTime? start = null, DateTime? end = null)
            => new SecurityStatsFilter { Start_Date = start, End_Date = end };

        private SecurityBookingService BuildService() => new SecurityBookingService(
            _bookingRepo.Object,   // repo
            null!,                 // repoRequest
            null!,                 // activitylogService
            null!,                 // accountingEntry
            null!,                 // calculator
            null!,                 // repoProduct
            null!,                 // bookingRequestService
            _txnRepo.Object,       // repoSecurityTransaction
            null!,                 // repoCouponSchedule
            null!,                 // repoCustomerPortfolio
            null!,                 // bondCalculationService
            null!,                 // discountCalculatorService
            null!,                 // env
            null!,                 // httpContextAccessor
            null!,                 // htppHelper
            null!,                 // loginService
            Mock.Of<ILogger<SecurityBookingService>>(),
            _subPortfolioRepo.Object,  // repoSubPortfolio
            _mtmRepo.Object,           // repoMtmInstrument
            null!,                     // repoGLMapping
            null!,                     // repoSubAccount
            _valuationRepo.Object);     // repoValuationEod

        private async Task<PortfolioOverviewResponse> Run(SecurityStatsFilter filter = null)
        {
            var result = await BuildService().GetPortfolioOverview(filter, null!);
            Assert.NotNull(result);
            Assert.NotNull(result.Data);
            return result.Data;
        }

        private static PortfolioCardData Card(PortfolioOverviewResponse r, string cat)
            => r.BankPosition.Single(c => c.Category == cat);

        private static PortfolioSummaryRow Row(PortfolioOverviewResponse r, string cat)
            => r.PortfolioSummary.Single(c => c.Portfolio == cat);

        // ════════════════════════════════════════════════════════════════════
        // Scope & classification
        // ════════════════════════════════════════════════════════════════════

        [Theory]
        [InlineData(BookingTransactionType.ThirdParty)]
        [InlineData(BookingTransactionType.SoloTrade)]
        [InlineData(BookingTransactionType.Settlement)]
        public async Task InternalTransactionTypes_AreExcludedFromAllAggregates(BookingTransactionType internalType)
        {
            Booking(type: BookingTransactionType.Buy, bookValue: 1000m, consideration: 1000m);
            // A large internal-type booking that must NOT leak into any aggregate.
            Booking(type: internalType, bookValue: 9_999_999m, consideration: 9_999_999m);

            var r = await Run();

            Assert.Equal(1000m, r.BankWideData.TotalBookValue);
            Assert.Equal(1000m, Card(r, "FVPL").BookValue);
        }

        [Fact]
        public async Task OpenShort_SellWithNonZeroFace_IsCountedAsHolding_NotRealized()
        {
            // A short sale that is still open (FaceValue != 0) is a live position.
            Booking(type: BookingTransactionType.Sell, faceValue: -100m, bookValue: -95m);

            var r = await Run();

            Assert.Equal(-95m, Card(r, "FVPL").BookValue);   // contributes to holdings
            Assert.Equal(0m, r.BankWideData.TotalRealizedPL); // not a realized sell
        }

        [Fact]
        public async Task ClosedSell_ZeroFace_IsRealized_NotHolding()
        {
            // Fully-closed sell: proceeds 1,050,000 less carrying (|face| 0 + premium 50,000).
            Booking(type: BookingTransactionType.Sell, faceValue: 0m,
                consideration: 1_050_000m, discountPremium: 50_000m, bookValue: 123m);

            var r = await Run();

            Assert.Equal(0m, Card(r, "FVPL").BookValue);            // excluded from holdings
            Assert.Equal(1_000_000m, r.BankWideData.TotalRealizedPL); // 1,050,000 - 50,000
        }

        [Fact]
        public async Task FullyClosedLong_ZeroFaceBookAndConsideration_ExcludedFromHoldings()
        {
            // SEC-214/291: a long fully sold is zeroed across FaceValue, BookValue AND Consideration
            // (PortFolioBalancing.porfolioUpdateForSell), so it drops off the overview instead of
            // lingering as a stale row. Contrast with the consideration-tracked holding above, which
            // keeps a non-zero Consideration and still renders — and with a fully MATURED position
            // below, which is also all-zero but stays visible (MaturityProcessingStatus.Completed).
            Booking(type: BookingTransactionType.Buy, faceValue: 0m, bookValue: 0m, consideration: 0m,
                settlement: SettlementStatus.Settled);

            var r = await Run();

            Assert.Equal(0m, Card(r, "FVPL").BookValue);
            Assert.Equal(0, Card(r, "FVPL").InstrumentCount); // excluded — not counted as a holding
        }

        [Fact]
        public async Task FullyMaturedPosition_ZeroBalances_StillIncludedInHoldings()
        {
            // A fully matured position (MaturityProcessorService zeroes FaceValue/BookValue/
            // Consideration and sets MaturityProcessingStatus.Completed) is the one exception to the
            // flat-drop rule above: it stays visible as a zero-balance row rather than disappearing,
            // so the instrument and its trade history remain reachable after it matures.
            Booking(type: BookingTransactionType.Buy, faceValue: 0m, bookValue: 0m, consideration: 0m,
                settlement: SettlementStatus.Settled, maturityProcessingStatus: MaturityProcessingStatus.Completed);

            var r = await Run();

            Assert.Equal(1, Card(r, "FVPL").InstrumentCount); // still counted as a holding
        }

        [Fact]
        public async Task DateFilter_ByValueDate_ScopesAggregates()
        {
            Booking(bookValue: 1000m, valueDate: new DateOnly(2026, 6, 15)); // in range
            Booking(bookValue: 5000m, valueDate: new DateOnly(2026, 1, 1));  // before range

            var r = await Run(Filter(new DateTime(2026, 6, 1), new DateTime(2026, 6, 30)));

            Assert.Equal(1000m, r.BankWideData.TotalBookValue);
        }

        // ════════════════════════════════════════════════════════════════════
        // Bank Position cards
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Cards_BookAndMarketValue_MatchSummaryRowAndBankWide_WithUnsettledLots()
        {
            // Regression guard: cards must use settled + pending (TotalBookOf), so a
            // position carrying an unsettled lot is not undercounted and the card, its
            // Portfolio Summary row, and the Bank Wide total all agree.
            Booking(category: Portfolio_Type_Category.FVPL, bookValue: 1000m,
                settlement: SettlementStatus.Settled, unsettledBook: 0m);
            Booking(category: Portfolio_Type_Category.FVPL, bookValue: 500m,
                settlement: SettlementStatus.Settled, unsettledBook: 300m, mtm: 20m);

            var r = await Run();

            var card = Card(r, "FVPL");
            var row = Row(r, "FVPL");

            // BookValue: 1000 + (500 settled + 300 pending) = 1800
            Assert.Equal(1800m, card.BookValue);
            Assert.Equal(1800m, row.BookValue.Total);
            Assert.Equal(1800m, r.BankWideData.TotalBookValue);
            Assert.Equal(1800m, r.BankPosition.Sum(c => c.BookValue)); // cards add up to bank-wide

            // MarketValue: 1800 + 20 MTM = 1820, identical across all three views.
            Assert.Equal(1820m, card.MarketValue);
            Assert.Equal(1820m, row.MarketValue.Total);
            Assert.Equal(1820m, r.BankWideData.TotalMarketValue);
        }

        [Fact]
        public async Task Card_BookValue_FallsBackToConsideration_WhenBookValueIsZero()
        {
            // EIR engine has not written BookValue yet → BvOf falls back to Consideration.
            Booking(bookValue: 0m, consideration: 777m, settlement: SettlementStatus.Settled);

            var r = await Run();

            Assert.Equal(777m, Card(r, "FVPL").BookValue);
        }

        [Fact]
        public async Task Card_UnrealizedPLOrOCI_IsSumOfMtm_AndMarketValueAddsIt()
        {
            Booking(category: Portfolio_Type_Category.FVOCI, bookValue: 1000m, mtm: 40m);
            Booking(category: Portfolio_Type_Category.FVOCI, bookValue: 500m, mtm: -10m);

            var card = Card(await Run(), "FVOCI");

            Assert.Equal(30m, card.UnrealizedPLOrOCI); // 40 - 10
            Assert.Equal(1500m, card.BookValue);
            Assert.Equal(1530m, card.MarketValue);      // 1500 + 30
        }

        [Fact]
        public async Task MarketValue_UsesQuotedPrice_NoFvplDoubleCount()
        {
            // Reproduces the reported bug (FGN-BONDS12312028-00000112): an FVPL 10,000,000 bought at 102
            // (cost 10,200,000), MTM'd to 104. The Valuation engine reset BookValue to fair value
            // 10,400,000 and Mtm_Adjustment holds the day's movement (200,298.31). Market value must be the
            // fair value 10,400,000 (FaceValue × 104/100), NOT BookValue + Mtm = 10,600,298.31 (which adds
            // the movement a second time — the double-count).
            Booking(category: Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_400_000m,
                mtm: 200_298.31m, settlement: SettlementStatus.Settled, securityName: "FGN112");
            _mtmRecords.Add(new MarkToMarketInstrument
            {
                InstrumentName = "FGN112", RevaluationDate = new DateOnly(2026, 9, 28), NewPrice = 104m
            });

            var r = await Run();

            Assert.Equal(10_400_000m, Card(r, "FVPL").MarketValue);
            Assert.Equal(10_400_000m, Row(r, "FVPL").MarketValue.Total);
            Assert.Equal(10_400_000m, r.BankWideData.TotalMarketValue);
            // Unrealized P&L is unchanged by this fix — still the raw stored MTM movement.
            Assert.Equal(200_298.31m, Card(r, "FVPL").UnrealizedPLOrOCI);
        }

        [Fact]
        public async Task Card_SubPortfolioCount_FromSubPortfolioTable_ExcludesDeleted()
        {
            // No trades for FVOCI, but sub-portfolios exist; deleted rows are filtered out.
            Sub(Portfolio_Type_Category.FVOCI);
            Sub(Portfolio_Type_Category.FVOCI);
            Sub(Portfolio_Type_Category.FVOCI, deleted: true);
            Sub(Portfolio_Type_Category.FVPL);

            var r = await Run();

            Assert.Equal(2, Card(r, "FVOCI").SubPortfolioCount);
            Assert.Equal(1, Card(r, "FVPL").SubPortfolioCount);
            Assert.Equal(0, Card(r, "HTM").SubPortfolioCount);
        }

        [Fact]
        public async Task Card_InstrumentCount_CountsDistinctProductIds()
        {
            var shared = Guid.NewGuid();
            Booking(productId: shared, bookValue: 10m);
            Booking(productId: shared, bookValue: 10m);       // same instrument
            Booking(productId: Guid.NewGuid(), bookValue: 10m); // different instrument

            Assert.Equal(2, Card(await Run(), "FVPL").InstrumentCount);
        }

        // ════════════════════════════════════════════════════════════════════
        // Bank Wide data
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task BankWide_SettledUnsettledSplit_AndMarketValues()
        {
            Booking(bookValue: 1000m, mtm: 30m, settlement: SettlementStatus.Settled);          // settled 1000
            Booking(bookValue: 500m, settlement: SettlementStatus.UnSettled, unsettledBook: 0m); // fragmented pending 500
            Booking(bookValue: 500m, settlement: SettlementStatus.Settled, unsettledBook: 300m); // settled 500 + pending 300

            var bw = (await Run()).BankWideData;

            Assert.Equal(1500m, bw.SettledBookValue);   // 1000 + 0 + 500
            Assert.Equal(800m, bw.UnsettledBookValue);  // 0 + 500 + 300
            Assert.Equal(2300m, bw.TotalBookValue);
            Assert.Equal(2330m, bw.TotalMarketValue);   // 2300 + 30 MTM
            Assert.Equal(1530m, bw.SettledMarketValue); // settled 1500 + all MTM (30)
            Assert.Equal(800m, bw.UnsettledMarketValue); // unsettled carries no MTM
        }

        [Fact]
        public async Task BankWide_WeightedAverageCost_UsesLongPositionsOnly()
        {
            Booking(faceValue: 1000m, bookValue: 1030m);  // long, WAC 103
            Booking(faceValue: -500m, bookValue: -400m,   // open short, excluded from WAC
                type: BookingTransactionType.Sell);

            Assert.Equal(103m, (await Run()).BankWideData.WeightedAverageCost); // 1030 / 1000 * 100
        }

        [Fact]
        public async Task BankWide_UnrealizedPL_ExcludesFvoci_AndOciMovementIsFvociOnly()
        {
            Booking(category: Portfolio_Type_Category.FVPL, bookValue: 100m, mtm: 15m, securityName: "PL_SEC");
            Booking(category: Portfolio_Type_Category.Amortized_Cost, bookValue: 100m, mtm: 5m, securityName: "HTM_SEC");
            Booking(category: Portfolio_Type_Category.FVOCI, bookValue: 100m, mtm: 25m, securityName: "OCI_SEC");
            Valuation("OCI_SEC", new DateOnly(2026, 6, 15), 25m, Portfolio_Type_Category.FVOCI);
            Valuation("PL_SEC", new DateOnly(2026, 6, 15), 15m, Portfolio_Type_Category.FVPL);

            var r = await Run();

            Assert.Equal(20m, r.BankWideData.TotalUnrealizedPL);  // FVPL 15 + HTM 5
            Assert.Equal(25m, r.BankWideData.TotalUnrealizedOCI); // FVOCI only
            Assert.Equal(25m, r.OciMovement);                     // EOD movement for FVOCI holdings only
        }

        [Fact]
        public async Task BankWide_RealizedPL_SumsClosedSells()
        {
            Booking(type: BookingTransactionType.Sell, faceValue: 0m, consideration: 500m, discountPremium: 100m);
            Booking(type: BookingTransactionType.Sell, faceValue: 0m, consideration: 300m, discountPremium: 50m);

            // (500 - 100) + (300 - 50) = 650
            Assert.Equal(650m, (await Run()).BankWideData.TotalRealizedPL);
        }

        [Fact]
        public async Task BankWide_RealizedPL_IncludesLongSaleRealizedFromTransactions()
        {
            // #5: a long sale records its realized P&L on the sell TRANSACTION (SecurityTransaction.RealizedPL),
            // because a long sale never creates a "closed Sell booking". The overview must ADD that stored
            // long-sale realized to the covered-short realized — otherwise a book of ordinary long sales
            // reports realized = 0.
            Booking(type: BookingTransactionType.Sell, faceValue: 0m, consideration: 500m, discountPremium: 100m); // covered short: 400
            var longHolding = Booking(category: Portfolio_Type_Category.FVPL, bookValue: 1000m);
            longHolding.Id = Guid.NewGuid();
            _transactions.Add(new SecurityTransaction { SecurityBookingId = longHolding.Id, RealizedPL = 250m });

            // covered-short 400 + long-sale 250 = 650
            Assert.Equal(650m, (await Run()).BankWideData.TotalRealizedPL);
        }

        [Fact]
        public async Task BankWide_UnsettledTradesCount_UsesAllBookings_IgnoresDateFilterAndInternalTypes()
        {
            Booking(settlement: SettlementStatus.UnSettled, valueDate: new DateOnly(2020, 1, 1)); // out of filter range
            Booking(settlement: SettlementStatus.UnSettled, type: BookingTransactionType.ThirdParty); // internal, excluded
            Booking(settlement: SettlementStatus.Settled); // settled, not counted

            var r = await Run(Filter(new DateTime(2026, 6, 1), new DateTime(2026, 6, 30)));

            Assert.Equal(1, r.BankWideData.UnsettledTradesCount);
        }

        // ════════════════════════════════════════════════════════════════════
        // Holdings Allocation pie
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task HoldingsAllocation_SplitsByProductType_ExcludesSells_AndComputesPercentages()
        {
            Booking(type: BookingTransactionType.Buy, productType: ProductType.InterestBearing, position: 700m);
            Booking(type: BookingTransactionType.Buy, productType: ProductType.NonInterestBearing, position: 300m);
            // A sell must be excluded from the allocation pie regardless of face value.
            Booking(type: BookingTransactionType.Sell, faceValue: -1m, productType: ProductType.InterestBearing, position: 999m);

            var h = (await Run()).HoldingsAllocation;

            Assert.Equal(1000m, h.TotalValue);
            Assert.Equal(700m, h.InterestBearingValue);
            Assert.Equal(300m, h.DiscountInstrumentValue);
            Assert.Equal(70m, h.InterestBearingPercentage);
            Assert.Equal(30m, h.DiscountInstrumentPercentage);
        }

        [Fact]
        public async Task HoldingsAllocation_ZeroTotal_ReturnsZeroPercentages_NoDivideByZero()
        {
            Booking(type: BookingTransactionType.Buy, productType: ProductType.InterestBearing, position: 0m);

            var h = (await Run()).HoldingsAllocation;

            Assert.Equal(0m, h.TotalValue);
            Assert.Equal(0m, h.InterestBearingPercentage);
            Assert.Equal(0m, h.DiscountInstrumentPercentage);
        }

        // ════════════════════════════════════════════════════════════════════
        // Trading Activity pie
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task TradingActivity_PurchaseVsSale_ByConsideration_WithPercentages()
        {
            Booking(type: BookingTransactionType.Buy, consideration: 800m);
            Booking(type: BookingTransactionType.Sell, faceValue: 0m, consideration: 200m);

            var t = (await Run()).TradingActivity;

            Assert.Equal(1000m, t.TotalValue);
            Assert.Equal(800m, t.PurchaseValue);
            Assert.Equal(200m, t.SaleValue);
            Assert.Equal(80m, t.PurchasePercentage);
            Assert.Equal(20m, t.SalePercentage);
        }

        [Fact]
        public async Task TradingActivity_ZeroTotal_ReturnsZeroPercentages()
        {
            var t = (await Run()).TradingActivity;

            Assert.Equal(0m, t.TotalValue);
            Assert.Equal(0m, t.PurchasePercentage);
            Assert.Equal(0m, t.SalePercentage);
        }

        // ════════════════════════════════════════════════════════════════════
        // Portfolio Summary table
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Summary_FaceAndBookValue_SettledUnsettledTotal()
        {
            Booking(category: Portfolio_Type_Category.FVPL,
                faceValue: 1_000_000m, bookValue: 1_010_000m,
                settlement: SettlementStatus.Settled,
                unsettledFace: 400_000m, unsettledBook: 404_000m);

            var row = Row(await Run(), "FVPL");

            Assert.Equal(1_000_000m, row.FaceValue.Settled);
            Assert.Equal(400_000m, row.FaceValue.Unsettled);
            Assert.Equal(1_400_000m, row.FaceValue.Total);

            Assert.Equal(1_010_000m, row.BookValue.Settled);
            Assert.Equal(404_000m, row.BookValue.Unsettled);
            Assert.Equal(1_414_000m, row.BookValue.Total);
        }

        [Fact]
        public async Task Summary_AvgEIRWeighted_IsBookValueWeighted()
        {
            Booking(category: Portfolio_Type_Category.FVOCI, bookValue: 1000m, eir: 0.10m);
            Booking(category: Portfolio_Type_Category.FVOCI, bookValue: 3000m, eir: 0.20m);

            // (0.10*1000 + 0.20*3000) / 4000 = 700/4000 = 0.175 fraction, surfaced ×100 as a percentage = 17.5
            Assert.Equal(17.5m, Row(await Run(), "FVOCI").AvgEIRWeighted);
        }

        [Fact]
        public async Task Summary_AvgEIRWeighted_ZeroBookValue_IsZero_NoDivideByZero()
        {
            Booking(category: Portfolio_Type_Category.FVPL, bookValue: 0m, consideration: 0m, eir: 0.15m);

            Assert.Equal(0m, Row(await Run(), "FVPL").AvgEIRWeighted);
        }

        [Fact]
        public async Task Summary_RealizedPL_IsNullForHtm_AndComputedForFvplFvoci()
        {
            Booking(category: Portfolio_Type_Category.Amortized_Cost, type: BookingTransactionType.Sell,
                faceValue: 0m, consideration: 400m, discountPremium: 100m);
            Booking(category: Portfolio_Type_Category.FVPL, type: BookingTransactionType.Sell,
                faceValue: 0m, consideration: 400m, discountPremium: 100m);

            var r = await Run();

            Assert.Null(Row(r, "HTM").RealizedPL);         // HTM realized P&L is not applicable
            Assert.Equal(300m, Row(r, "FVPL").RealizedPL); // 400 - 100
        }

        [Fact]
        public async Task Summary_WeightedAverageCost_UsesLongPositionsOnly()
        {
            Booking(category: Portfolio_Type_Category.FVPL, faceValue: 2000m, bookValue: 2100m); // WAC 105
            Booking(category: Portfolio_Type_Category.FVPL, faceValue: -1000m, bookValue: -900m, // short excluded
                type: BookingTransactionType.Sell);

            Assert.Equal(105m, Row(await Run(), "FVPL").WeightedAverageCost);
        }

        // ════════════════════════════════════════════════════════════════════
        // P&L movement chart + OCI movement
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task PLMovement_IsGroupedByBusinessDateAndSummed_Ordered()
        {
            Booking(category: Portfolio_Type_Category.FVOCI, bookValue: 100m, securityName: "SEC_A");
            Booking(category: Portfolio_Type_Category.FVPL, bookValue: 100m, securityName: "SEC_B");
            Valuation("SEC_A", new DateOnly(2026, 6, 1), 100m, Portfolio_Type_Category.FVOCI);
            Valuation("SEC_A", new DateOnly(2026, 6, 2), 200m, Portfolio_Type_Category.FVOCI);
            Valuation("SEC_B", new DateOnly(2026, 6, 1), 50m, Portfolio_Type_Category.FVPL);

            var r = await Run();

            Assert.Equal(2, r.PLMovementOverTime.Count);
            Assert.Equal("01/06", r.PLMovementOverTime[0].Date);
            Assert.Equal(150m, r.PLMovementOverTime[0].PL);   // 100 (SEC_A) + 50 (SEC_B)
            Assert.Equal("02/06", r.PLMovementOverTime[1].Date);
            Assert.Equal(200m, r.PLMovementOverTime[1].PL);
        }

        [Fact]
        public async Task PLMovement_RespectsDateFilterOnBusinessDate()
        {
            Booking(category: Portfolio_Type_Category.FVOCI, bookValue: 100m, securityName: "SEC_A",
                valueDate: new DateOnly(2026, 6, 1));
            Valuation("SEC_A", new DateOnly(2026, 6, 1), 100m, Portfolio_Type_Category.FVOCI);   // in range
            Valuation("SEC_A", new DateOnly(2026, 7, 1), 999m, Portfolio_Type_Category.FVOCI);   // out of range

            var r = await Run(Filter(new DateTime(2026, 6, 1), new DateTime(2026, 6, 30)));

            Assert.Single(r.PLMovementOverTime);
            Assert.Equal(100m, r.PLMovementOverTime[0].PL);
            Assert.Equal(100m, r.OciMovement);
        }

        // ════════════════════════════════════════════════════════════════════
        // Empty / edge
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task EmptyPortfolio_ReturnsZeroedResponse_WithoutThrowing()
        {
            var r = await Run();

            Assert.Equal(3, r.BankPosition.Count); // FVPL, FVOCI, HTM always present
            Assert.All(r.BankPosition, c => Assert.Equal(0m, c.BookValue));
            Assert.Equal(0m, r.BankWideData.TotalBookValue);
            Assert.Equal(0m, r.BankWideData.WeightedAverageCost);
            Assert.Empty(r.PLMovementOverTime);
            Assert.Equal(0m, r.OciMovement);
        }
    }
}
