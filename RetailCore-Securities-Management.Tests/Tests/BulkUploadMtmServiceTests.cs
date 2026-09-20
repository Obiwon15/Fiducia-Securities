using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Model;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for BulkUploadMtmService — the MTM bulk price-upload validation and submit path.
    /// The real per-row validation runs; the product / MTM / booking repositories and the downstream
    /// MarkToMarketService are mocked.
    ///
    /// Covers each row-validation rule (price ceiling, future date, missing/inactive instrument,
    /// duplicate valuation date within the file and against stored rows, back-dating before the last
    /// approved MTM, trade-date/maturity bounds, no-active-position warning), the FVPL/FVOCI
    /// eligibility rule (an instrument also held in HTM must NOT be rejected), the submit gate, and
    /// the upload-file guard.
    /// </summary>
    public class BulkUploadMtmServiceTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();
        private readonly Mock<IMarkToMarketService> _mtmService = new();

        private readonly BulkUploadMtmService _service;

        private const string INSTRUMENT = "FGN 12% 2028";
        private readonly DateOnly _today = DateOnly.FromDateTime(DateTime.UtcNow);

        private Product _product;
        private readonly List<MarkToMarketInstrument> _mtmRows = new();
        private readonly List<SecurityBooking> _bookings = new();

        public BulkUploadMtmServiceTests()
        {
            _service = new BulkUploadMtmService(_bookingRepo.Object, _mtmService.Object, _productRepo.Object, _mtmRepo.Object);

            _product = new Product
            {
                Id = Guid.NewGuid(),
                SecurityName = INSTRUMENT,
                InstrumentName = INSTRUMENT,
                SecurityCode = "FGN-2028-12",
                State = ProductState.Active,
                ProductType = ProductType.InterestBearing
            };
            // Default: one eligible FVPL holding, traded a year ago, maturing in two years.
            _bookings.Add(Booking(Portfolio_Type_Category.FVPL));

            _productRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<Product, bool>>>())).ReturnsAsync(() => _product);
            _mtmRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>())).ReturnsAsync(() => _mtmRows);
            _bookingRepo.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SecurityBooking, bool>>>(),
                    It.IsAny<Func<IQueryable<SecurityBooking>, IOrderedQueryable<SecurityBooking>>>(),
                    It.IsAny<Expression<Func<SecurityBooking, object>>[]>()))
                .ReturnsAsync(() => _bookings.AsQueryable());
            _mtmService.Setup(s => s.UpdatePriceMTM(It.IsAny<MarkToMarketSecuritiesModel>(), It.IsAny<AppUser>()))
                .ReturnsAsync(new AppResponse<Guid>(Guid.NewGuid()));
        }

        private SecurityBooking Booking(Portfolio_Type_Category cat)
            => new SecurityBooking
            {
                ProductId = _product?.Id ?? Guid.NewGuid(),
                SecurityName = INSTRUMENT,
                Portfolio_Type_Category = cat,
                ProductType = ProductType.InterestBearing,
                TradeDate = _today.AddYears(-1),
                MaturityDate = _today.AddYears(2)
            };

        private BulkMtmImportModel Row(decimal? price = 50m, DateOnly? date = null, string name = INSTRUMENT)
            => new BulkMtmImportModel { ProductName = name, NewPrice = price, RevaluationDate = date ?? _today };

        private async Task<BulkMtmImportResponseModel> ValidateOne(BulkMtmImportModel row)
            => (await _service.Validate(new List<BulkMtmImportModel> { row })).Single();

        private static AppUser User()
            => new AppUser(new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Name, "User")
            })));

        // ── Happy path ───────────────────────────────────────────────────────────

        [Fact]
        public async Task ValidRow_HasNoErrors_AndIsAccepted()
        {
            var r = await ValidateOne(Row());

            Assert.Empty(r.Errors);
            Assert.True(r.status);
            Assert.True(r.IsActive);
            Assert.Equal(ProductType.InterestBearing, r.ProductType);
            Assert.Equal("FGN-2028-12", r.InstrumentCode);
        }

        // ── Field-level validation ────────────────────────────────────────────────

        [Fact]
        public async Task PriceAboveCeiling_IsRejected()
        {
            var r = await ValidateOne(Row(price: 200_000_000_000m)); // > 100bn ceiling
            Assert.Contains(r.Errors, e => e.Contains("must not exceed"));
            Assert.False(r.status);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public async Task NonPositivePrice_IsRejected(decimal price)
        {
            var r = await ValidateOne(Row(price: price));
            Assert.Contains("New Price is required", r.Errors);
        }

        [Fact]
        public async Task FutureValuationDate_IsAccepted()
        {
            var r = await ValidateOne(Row(date: _today.AddDays(5)));
            Assert.DoesNotContain(BulkMtmImportResponseModel.BackdatedValuationDateError, r.Errors);
        }

        [Fact]
        public async Task BackdatedValuationDate_IsRejected()
        {
            var r = await ValidateOne(Row(date: _today.AddDays(-1)));
            Assert.Contains(BulkMtmImportResponseModel.BackdatedValuationDateError, r.Errors);
            Assert.False(r.status);
        }

        [Fact]
        public async Task TodayValuationDate_IsAccepted()
        {
            var r = await ValidateOne(Row(date: _today));
            Assert.DoesNotContain(BulkMtmImportResponseModel.BackdatedValuationDateError, r.Errors);
        }

        // ── Instrument existence / state ────────────────────────────────────────────

        [Fact]
        public async Task UnknownInstrument_IsRejected()
        {
            _product = null;
            var r = await ValidateOne(Row());
            Assert.Contains("Instrument does not exist", r.Errors);
            Assert.False(r.status);
        }

        [Fact]
        public async Task InactiveInstrument_IsRejected()
        {
            _product.State = ProductState.Inactive;
            var r = await ValidateOne(Row());
            Assert.Contains("Instrument is not active", r.Errors);
        }

        // ── Duplicate / ordering rules ──────────────────────────────────────────────

        [Fact]
        public async Task DuplicateValuationDate_WithinSameUpload_FlagsSecondRow()
        {
            var d = _today.AddDays(-1);
            var results = await _service.Validate(new List<BulkMtmImportModel> { Row(date: d), Row(date: d) });

            Assert.DoesNotContain(BulkMtmImportResponseModel.DuplicateValuationDateError, results[0].Errors);
            Assert.Contains(BulkMtmImportResponseModel.DuplicateValuationDateError, results[1].Errors);
        }

        [Fact]
        public async Task ValuationDate_MatchingStoredRow_IsRejectedAsDuplicate()
        {
            var d = _today.AddDays(-1);
            _mtmRows.Add(new MarkToMarketInstrument { InstrumentName = INSTRUMENT, RevaluationDate = d, ProductType = ProductType.InterestBearing });

            var r = await ValidateOne(Row(date: d));
            Assert.Contains(BulkMtmImportResponseModel.DuplicateValuationDateError, r.Errors);
        }

        [Fact]
        public async Task ValuationDate_BeforeLastApprovedMtm_IsRejected()
        {
            _mtmRows.Add(new MarkToMarketInstrument
            {
                InstrumentName = INSTRUMENT, RevaluationDate = _today.AddDays(-1),
                ProductType = ProductType.InterestBearing, ApprovedOn = DateTime.UtcNow
            });

            var r = await ValidateOne(Row(date: _today.AddDays(-10))); // earlier than last approved
            Assert.Contains(r.Errors, e => e.Contains("earlier than last approved MTM date"));
        }

        // ── Booking / eligibility rules ─────────────────────────────────────────────

        [Fact]
        public async Task NoActivePosition_IsWarningNotBlocking()
        {
            _bookings.Clear(); // instrument exists but has no booking

            var r = await ValidateOne(Row());

            Assert.Contains(BulkMtmImportResponseModel.NoActivePositionError, r.Errors);
            Assert.False(r.IsActive);
            Assert.True(r.status); // NoActivePosition is non-blocking — price is still stored
        }

        [Fact]
        public async Task InstrumentHeldOnlyInHtm_IsRejectedAsUnsupported()
        {
            _bookings.Clear();
            _bookings.Add(Booking(Portfolio_Type_Category.Amortized_Cost)); // HTM only

            var r = await ValidateOne(Row());

            Assert.Contains(r.Errors, e => e.Contains("does not support MTM"));
            Assert.False(r.status);
        }

        [Fact]
        public async Task InstrumentHeldInHtmAndFvpl_IsEligible()
        {
            // Regression guard: an instrument ALSO held in HTM must not be wrongly rejected when an
            // eligible FVPL/FVOCI holding exists — MTM still needs the price for the FVPL lot.
            _bookings.Clear();
            _bookings.Add(Booking(Portfolio_Type_Category.Amortized_Cost));
            _bookings.Add(Booking(Portfolio_Type_Category.FVPL));

            var r = await ValidateOne(Row());

            Assert.DoesNotContain(r.Errors, e => e.Contains("does not support MTM"));
            Assert.True(r.status);
        }

        [Fact]
        public async Task ValuationDate_BeforeEarliestTradeDate_IsRejected()
        {
            _bookings.Clear();
            var b = Booking(Portfolio_Type_Category.FVPL);
            b.TradeDate = _today.AddDays(-1);
            _bookings.Add(b);

            var r = await ValidateOne(Row(date: _today.AddDays(-10))); // before trade date
            Assert.Contains(r.Errors, e => e.Contains("earlier than trade date"));
        }

        [Fact]
        public async Task ValuationDate_AfterMaturity_IsRejected()
        {
            _bookings.Clear();
            var b = Booking(Portfolio_Type_Category.FVPL);
            b.TradeDate = _today.AddYears(-3);
            b.MaturityDate = _today.AddDays(-5); // matured
            _bookings.Add(b);

            var r = await ValidateOne(Row(date: _today.AddDays(-1)));
            Assert.Contains(r.Errors, e => e.Contains("matured before valuation date"));
        }

        // ── Submit gate ─────────────────────────────────────────────────────────────

        [Fact]
        public async Task ValidateForSubmit_Throws_WhenAnyRowHasBlockingErrors()
        {
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.ValidateForSubmit(new List<BulkMtmImportModel> { Row(date: _today.AddDays(-5)) })); // backdated = blocking
        }

        [Fact]
        public async Task ValidateForSubmit_Passes_WhenOnlyNonBlockingWarnings()
        {
            _bookings.Clear(); // NoActivePosition warning only
            var result = await _service.ValidateForSubmit(new List<BulkMtmImportModel> { Row() });
            Assert.Single(result);
        }

        [Fact]
        public async Task AddMtmBulkUpload_SubmitsValidatedRowsToMarkToMarketService()
        {
            var rows = new List<BulkMtmImportResponseModel>
            {
                new() { InstrumentName = INSTRUMENT, RevaluationDate = _today, NewPrice = 50m }
            };

            var result = await _service.AddMtmBulkUpload(rows, ProductType.InterestBearing, User(), "ok to load");

            Assert.True(result.Succeeded);
            _mtmService.Verify(s => s.UpdatePriceMTM(
                It.Is<MarkToMarketSecuritiesModel>(m => m.ProductType == ProductType.InterestBearing && !m.IsDraft),
                It.IsAny<AppUser>()), Times.Once);
        }

        [Fact]
        public async Task AddMtmBulkUpload_DuplicateInstrumentRows_SkipsDuplicatesAndSubmitsFirstOccurrence()
        {
            // 3 rows for the same instrument+date: the 1st should go through, the other 2 should be
            // skipped as duplicates rather than failing the whole batch.
            var d = _today;
            var rows = new List<BulkMtmImportResponseModel>
            {
                new() { InstrumentName = INSTRUMENT, RevaluationDate = d, NewPrice = 50m },
                new() { InstrumentName = INSTRUMENT, RevaluationDate = d, NewPrice = 51m },
                new() { InstrumentName = INSTRUMENT, RevaluationDate = d, NewPrice = 52m },
            };

            var result = await _service.AddMtmBulkUpload(rows, ProductType.InterestBearing, User(), "ok to load");

            Assert.True(result.Succeeded);
            Assert.Contains("2 row(s) skipped", result.Message);
            _mtmService.Verify(s => s.UpdatePriceMTM(
                It.Is<MarkToMarketSecuritiesModel>(m => m.markToMarketModel.Count == 1 && m.markToMarketModel[0].NewPrice == 50m),
                It.IsAny<AppUser>()), Times.Once);
        }

        [Fact]
        public async Task AddMtmBulkUpload_AllRowsInvalid_ReturnsFailureWithoutSubmitting()
        {
            var rows = new List<BulkMtmImportResponseModel>
            {
                new() { InstrumentName = INSTRUMENT, RevaluationDate = _today.AddDays(-5), NewPrice = 50m } // backdated
            };

            var result = await _service.AddMtmBulkUpload(rows, ProductType.InterestBearing, User(), "ok to load");

            Assert.False(result.Succeeded);
            _mtmService.Verify(s => s.UpdatePriceMTM(It.IsAny<MarkToMarketSecuritiesModel>(), It.IsAny<AppUser>()), Times.Never);
        }

        // ── Upload file guard ─────────────────────────────────────────────────────────

        [Fact]
        public void ReadBulkImportModels_NullFile_Throws()
            => Assert.Throws<ValidationException>(() => _service.ReadBulkImportModels(null));

        [Fact]
        public void ReadBulkImportModels_EmptyFile_Throws()
        {
            var file = new Mock<IFormFile>();
            file.SetupGet(f => f.Length).Returns(0);
            Assert.Throws<ValidationException>(() => _service.ReadBulkImportModels(file.Object));
        }

        [Fact]
        public void ReadBulkImportModels_Csv_TrimsProductCodeWhitespace()
        {
            var csv = "ProductCode,ValuationDate (MM/DD/YYYY),NewPrice\r\n"
                     + $"  {INSTRUMENT}  ,04/09/2026,50\r\n";
            var bytes = System.Text.Encoding.UTF8.GetBytes(csv);
            var stream = new System.IO.MemoryStream(bytes);

            var file = new Mock<IFormFile>();
            file.SetupGet(f => f.Length).Returns(bytes.Length);
            file.SetupGet(f => f.FileName).Returns("upload.csv");
            file.Setup(f => f.OpenReadStream()).Returns(stream);

            var records = _service.ReadBulkImportModels(file.Object);

            Assert.Equal(INSTRUMENT, Assert.Single(records).ProductName);
        }
    }
}
