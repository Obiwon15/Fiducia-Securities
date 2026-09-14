using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CustomerTrade;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerTradeFeature;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for CustomerTradeService.ApproveFromBookingRequestAsync — the CASA customer
    /// interest-bearing Buy/Sell money path. The real service logic runs; every repository,
    /// the bond calculator, the account-entry (journal) boundary and the activity log are mocked.
    ///
    /// Covers the maker-checker and input guards, product/portfolio/GL validation, the buy
    /// sufficiency vs sell active-check split, sub-account balance enforcement, and the state
    /// changes each side produces (transaction built, treasury booking moved, customer holding
    /// upserted/reduced, sub-account debited/credited, journal posted).
    ///
    /// Dispatch is intentionally crossed for CASA: a Buy request is posted through PostSellAsync
    /// and a Sell request through PostBuyAsync (CustomerTradeService.cs — the isBuy ? PostSellAsync
    /// : PostBuyAsync branch), so the "Buy_*"/"Sell_*" test names below describe the incoming
    /// model.BookingTransactionType, not which Post*Async method or CustomerTrade_* journal call
    /// actually fires for it.
    /// </summary>
    public class CustomerTradeServiceTests
    {
        private readonly Mock<IGenericRepository<CustomerSecuritiesHolding>> _holdingRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _txRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _portfolioCategoryRepo = new();
        private readonly Mock<IGenericRepository<CustomerTradeGLMapping>> _glMappingRepo = new();
        private readonly Mock<IGenericRepository<CustomerPortfolio>> _customerPortfolioRepo = new();
        private readonly Mock<IGenericRepository<SubAccount>> _subAccountRepo = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _securityBookingRepo = new();
        private readonly Mock<IBondCalculationService> _bondCalc = new();
        private readonly Mock<IAccountEntry> _accountEntry = new();
        private readonly Mock<ISecurityActivityLogService> _activityLog = new();

        private readonly CustomerTradeService _service;

        // Wired defaults (a valid settled BUY); individual tests mutate one field to hit a branch.
        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _cpId = Guid.NewGuid();
        private readonly Guid _subId = Guid.NewGuid();
        private readonly Guid _subAccountId = Guid.NewGuid();
        private readonly DateOnly _today = DateOnly.FromDateTime(DateTime.Now.Date);

        private Product _product;
        private CustomerPortfolio _portfolio;
        private SubPortfolio _sub;
        private SecurityBooking _treasury;
        private CustomerTradeGLMapping _gl;
        private PortfolioCategory _portfolioCategory;
        private SubAccount _subAccount;
        private CalcInvestmentBondResponse _calc;
        private CustomerSecuritiesHolding _existingHolding; // null => no existing holding

        private SecurityTransaction _addedTx;
        private readonly List<SecurityBooking> _updatedTreasury = new();
        private readonly List<CustomerSecuritiesHolding> _addedHoldings = new();
        private readonly List<CustomerSecuritiesHolding> _updatedHoldings = new();
        private readonly List<SubAccount> _updatedSubAccounts = new();
        private readonly List<NewSecurityBookingLogModel> _logs = new();

        public CustomerTradeServiceTests()
        {
            _service = new CustomerTradeService(
                _holdingRepo.Object, _txRepo.Object, _productRepo.Object, _subPortfolioRepo.Object,
                _portfolioCategoryRepo.Object, _glMappingRepo.Object, _customerPortfolioRepo.Object,
                _subAccountRepo.Object, _securityBookingRepo.Object, _bondCalc.Object,
                _accountEntry.Object, _activityLog.Object);

            _product = new Product
            {
                Id = _productId,
                ProductType = ProductType.InterestBearing,
                State = ProductState.Active,
                MaturityDate = _today.AddYears(2),
                InterestBearingInstrumentType = Security_Category.FGN_Bonds,
                CouponRate = 12m,
                CouponFrequency = SecurityPurchaseIntervals.SemiAnnually,
                CountBasis = CountBasis.Actual_365,
                SecurityName = "FGN 12% 2028",
                SecurityCode = "FGN-2028-12",
                Currency = "NGN"
            };
            _portfolio = new CustomerPortfolio { Id = _cpId, CustomerId = "CUST-123" };
            _sub = new SubPortfolio
            {
                Id = _subId,
                Status = SubPortfolioStatus.Active,
                PortfolioCategory = Portfolio_Type_Category.FVPL,
                TotalFaceValue = 10_000_000m,
                TotalPremium = 200_000m,
                TotalDiscount = 100_000m,
                SubPortfolioName = "Treasury A"
            };
            _treasury = new SecurityBooking
            {
                Id = Guid.NewGuid(),
                ProductId = _productId,
                SubPortfolioId = _subId,
                FaceValue = 10_000_000m,
                BookValue = 10_000_000m,
                Premium = 0m,
                Discount = 0m
            };
            _gl = new CustomerTradeGLMapping
            {
                SecurityCategory = Security_Category.FGN_Bonds,
                State = ProductState.Active,
                CustomerSecuritiesAssetAccount = "1001",
                CustomerAccruedInterestAccount = "1002",
                CustomerSettlementControlAccount = "1003",
                SuspenseAccount = "1004"
            };
            _portfolioCategory = new PortfolioCategory
            {
                Category = Portfolio_Type_Category.FVPL,
                Sub_Category = Security_Category.FGN_Bonds,
                State = ProductState.Active
            };
            _subAccount = new SubAccount { Id = _subAccountId, Amount = 5_000_000m, Name = "SubAcct", Currency = "NGN" };
            _calc = new CalcInvestmentBondResponse
            {
                CleanValue = 1_000_000m,
                CouponReceivable = 9_863m,
                BondConsideration = 1_009_863m,
                DiscountPremiumAmount = 0m,
                Premium = 0m,
                Discount = 0m,
                DirtyPrice = 100.9863m,
                YieldRate = 12m
            };
            _existingHolding = null;

            _productRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _product);
            _customerPortfolioRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _portfolio);
            _subPortfolioRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _sub);
            _glMappingRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<CustomerTradeGLMapping, bool>>>())).ReturnsAsync(() => _gl);
            _portfolioCategoryRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>())).ReturnsAsync(() => _portfolioCategory);
            _securityBookingRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBooking, bool>>>())).ReturnsAsync(() => _treasury);
            _subAccountRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>())).ReturnsAsync(() => _subAccount);
            _holdingRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<CustomerSecuritiesHolding, bool>>>())).ReturnsAsync(() => _existingHolding);
            _bondCalc.Setup(b => b.AllBondCalc(It.IsAny<CalcInvestmentBondModel>(), It.IsAny<bool>()))
                .Returns(() => new AppResponse<CalcInvestmentBondResponse>(_calc));

            _txRepo.Setup(r => r.AddAsync(It.IsAny<SecurityTransaction>()))
                .Callback<SecurityTransaction>(t => _addedTx = t).ReturnsAsync((SecurityTransaction t) => t);
            _holdingRepo.Setup(r => r.AddAsync(It.IsAny<CustomerSecuritiesHolding>()))
                .Callback<CustomerSecuritiesHolding>(h => _addedHoldings.Add(h)).ReturnsAsync((CustomerSecuritiesHolding h) => h);
            _holdingRepo.Setup(r => r.UpdateAsync(It.IsAny<CustomerSecuritiesHolding>()))
                .Callback<CustomerSecuritiesHolding>(h => _updatedHoldings.Add(h)).Returns(Task.CompletedTask);
            _securityBookingRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityBooking>()))
                .Callback<SecurityBooking>(b => _updatedTreasury.Add(b)).Returns(Task.CompletedTask);
            _subAccountRepo.Setup(r => r.UpdateAsync(It.IsAny<SubAccount>()))
                .Callback<SubAccount>(s => _updatedSubAccounts.Add(s)).Returns(Task.CompletedTask);
            _activityLog.Setup(a => a.AddLog(It.IsAny<NewSecurityBookingLogModel>()))
                .Callback<NewSecurityBookingLogModel>(l => _logs.Add(l)).Returns(Task.CompletedTask);
        }

        // ── Builders ────────────────────────────────────────────────────────────

        private NewBookingModel Model(BookingTransactionType type = BookingTransactionType.Buy, DateOnly? valueDate = null)
            => new NewBookingModel
            {
                BookingType = BookingType.Customer,
                ProductType = ProductType.InterestBearing,
                BookingTransactionType = type,
                ProductId = _productId,
                CustomerPortfolioId = _cpId,
                SubPortfolioId = _subId,
                SubAccountId = _subAccountId,
                FaceValue = 1_000_000m,
                Price = 100m,
                TradeDate = _today,
                ValueDate = valueDate ?? _today,
                CustomerAccountNo = "CUST-ACC-001"
            };

        private static SecurityBookingRequest Request(NewBookingModel model, string createdById = "maker-1")
            => new SecurityBookingRequest
            {
                Id = Guid.NewGuid(),
                Created_By = "Maker",
                Created_By_Id = createdById,
                MetaInfo = model is null ? null : JsonSerializer.Serialize(model,
                    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
            };

        private static AppUser User(string userId = "checker-1", bool super = false)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Name, "Checker"),
                new Claim("branch", "BR"),
                new Claim("branch_code", "BR01"),
                new Claim("branch_name", "Main"),
            };
            if (super) claims.Add(new Claim("is_super", "true"));
            return new AppUser(new ClaimsPrincipal(new ClaimsIdentity(claims)));
        }

        private Task Approve(NewBookingModel model, AppUser user = null, string createdById = "maker-1")
            => _service.ApproveFromBookingRequestAsync(Request(model, createdById), user ?? User(), "token");

        private static async Task<string> ThrowsMessage(Func<Task> act)
        {
            var ex = await Assert.ThrowsAsync<ValidationException>(act);
            return ex.Message;
        }

        // ════════════════════════════════════════════════════════════════════════
        // Guards & validation
        // ════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task NullMetaInfo_Throws()
        {
            var msg = await ThrowsMessage(() => _service.ApproveFromBookingRequestAsync(
                Request(null), User(), "token"));
            Assert.Contains("payload is missing", msg);
        }

        [Fact]
        public async Task NotCasaCustomerTrade_Throws()
        {
            var m = Model();
            m.BookingType = BookingType.CouterParty; // not a CASA customer trade
            var msg = await ThrowsMessage(() => Approve(m));
            Assert.Contains("not a CASA customer interest-bearing trade", msg);
        }

        [Fact]
        public async Task MakerEqualsChecker_NonSuper_Throws()
        {
            var msg = await ThrowsMessage(() => Approve(Model(), User("same-user"), createdById: "same-user"));
            Assert.Contains("maker and checker cannot be the same", msg);
        }

        [Fact]
        public async Task MakerEqualsChecker_Super_IsAllowed()
        {
            _existingHolding = BuildHolding(1_000_000m, 1_000_000m); // Buy routes to PostSellAsync (reduction) → needs a position (§5.2)
            await Approve(Model(), User("same-user", super: true), createdById: "same-user");
            Assert.NotNull(_addedTx); // proceeded to build & persist the trade
        }

        [Fact]
        public async Task ProductNotFound_Throws()
        {
            _product = null;
            var msg = await ThrowsMessage(() => Approve(Model()));
            Assert.Contains("not found", msg);
        }

        [Fact]
        public async Task CustomerPortfolioNotFound_Throws()
        {
            _portfolio = null;
            Assert.Contains("Customer portfolio", await ThrowsMessage(() => Approve(Model())));
        }

        [Fact]
        public async Task BlankCustomerId_Throws()
        {
            _portfolio = new CustomerPortfolio { Id = _cpId, CustomerId = null, CustomerNumber = null };
            Assert.Contains("Customer ID could not be resolved", await ThrowsMessage(() => Approve(Model())));
        }

        [Fact]
        public async Task NullSecurityCategory_Throws()
        {
            _product.InterestBearingInstrumentType = null;
            Assert.Contains("no security category", await ThrowsMessage(() => Approve(Model())));
        }

        [Fact]
        public async Task ProductNotInterestBearing_Throws()
        {
            _product.ProductType = ProductType.NonInterestBearing;
            // Model still says InterestBearing so the CASA guard passes; the service's Validate() catches it.
            var m = Model();
            Assert.Contains("not interest-bearing", await ThrowsMessage(() => Approve(m)));
        }

        [Fact]
        public async Task TradeDateAfterValueDate_Throws()
        {
            var m = Model();
            m.TradeDate = _today.AddDays(5);
            m.ValueDate = _today;
            Assert.Contains("Trade Date must not be after Value Date", await ThrowsMessage(() => Approve(m)));
        }

        [Fact]
        public async Task InactiveProduct_Throws()
        {
            _product.State = ProductState.Inactive;
            Assert.Contains("is not active", await ThrowsMessage(() => Approve(Model())));
        }

        [Fact]
        public async Task MaturedProduct_Throws()
        {
            _product.MaturityDate = _today.AddDays(-1); // matured before value date
            Assert.Contains("has matured", await ThrowsMessage(() => Approve(Model())));
        }

        [Fact]
        public async Task MissingCustomerAccount_Throws()
        {
            var m = Model();
            m.CustomerAccountNo = "  ";
            Assert.Contains("Customer funding/settlement account is required", await ThrowsMessage(() => Approve(m)));
        }

        [Fact]
        public async Task GlMappingNotFound_Throws()
        {
            _gl = null;
            Assert.Contains("No active Customer Trade GL Mapping", await ThrowsMessage(() => Approve(Model())));
        }

        [Fact]
        public async Task IncompleteGlMapping_Throws()
        {
            _gl.SuspenseAccount = null; // one required account missing
            Assert.Contains("is incomplete", await ThrowsMessage(() => Approve(Model())));
        }

        [Fact]
        public async Task Buy_SubPortfolioNotActive_Throws()
        {
            _sub.Status = SubPortfolioStatus.Inactive;
            Assert.Contains("is not active", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Buy))));
        }

        [Fact]
        public async Task Buy_InsufficientTreasuryFace_Throws()
        {
            _treasury.FaceValue = 500_000m; // less than the 1,000,000 buy
            Assert.Contains("insufficient face value", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Buy))));
        }

        [Fact]
        public async Task Sell_SubPortfolioNotActive_Throws()
        {
            _sub.Status = SubPortfolioStatus.Inactive;
            Assert.Contains("is not active", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Sell))));
        }

        [Fact]
        public async Task SubAccountNotFound_Throws()
        {
            _subAccount = null;
            _existingHolding = BuildHolding(2_000_000m, 2_000_000m); // Buy routes to PostSellAsync → give it a position so the flow reaches the sub-account step
            Assert.Contains("Sub Account not found", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Buy))));
        }

        [Fact]
        public async Task Sell_InsufficientSubAccountBalance_Throws()
        {
            _subAccount.Amount = 100m; // far less than the 1,000,000 sell reduces it by
            _existingHolding = BuildHolding(faceValue: 2_000_000m, acquisitionCost: 2_000_000m);
            Assert.Contains("Insufficient balance", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Sell))));
        }

        // ════════════════════════════════════════════════════════════════════════
        // Buy — happy path & state changes
        // ════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Buy_NoExistingHolding_IsRejected_NoShortSelling()
        {
            // Incoming Buy is routed through PostSellAsync (the holding-reduction path). With no
            // existing holding this is a naked short, which doc §5.2 forbids — it must be rejected,
            // NOT seeded as an inactive placeholder (the pre-§5.2 behavior). Nothing is posted.
            _existingHolding = null;

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => Approve(Model(BookingTransactionType.Buy)));

            Assert.Contains("short selling is not allowed", ex.Message);
            Assert.Null(_addedTx);              // trade never persisted
            Assert.Empty(_addedHoldings);       // no placeholder holding created
            Assert.Empty(_updatedHoldings);
            Assert.Empty(_updatedTreasury);     // treasury untouched
            _accountEntry.VerifyNoOtherCalls(); // no CAMS journal fired
        }

        [Fact]
        public async Task Buy_ExceedingHeldFaceValue_IsRejected_NoShortSelling()
        {
            // Holds 500k but the incoming Buy (routed to PostSellAsync) would reduce by 1M → would go
            // short, must be blocked (doc §5.2). Nothing posted.
            _existingHolding = BuildHolding(faceValue: 500_000m, acquisitionCost: 500_000m);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => Approve(Model(BookingTransactionType.Buy)));

            Assert.Contains("exceeds the customer's held face value", ex.Message);
            Assert.Empty(_updatedHoldings);
            Assert.Empty(_updatedTreasury);
        }

        [Fact]
        public async Task Buy_FutureValueDate_MarksTransactionUnsettled()
        {
            _existingHolding = BuildHolding(2_000_000m, 2_000_000m); // Buy routes to PostSellAsync (reduction) → needs a position (§5.2)
            await Approve(Model(BookingTransactionType.Buy, valueDate: _today.AddDays(3)));

            Assert.True(_addedTx.IsFutureTransaction);
            Assert.Equal(SettlementStatus.UnSettled, _addedTx.SettlementStatus);
            Assert.Null(_addedTx.SettleDate);
        }

        [Fact]
        public async Task Buy_ExistingHolding_PostSellAsync_ReducesHoldingProRata()
        {
            _existingHolding = BuildHolding(faceValue: 4_000_000m, acquisitionCost: 4_000_000m, accrued: 1_000m);

            await Approve(Model(BookingTransactionType.Buy));

            Assert.Empty(_addedHoldings);                            // updated, not created
            var h = Assert.Single(_updatedHoldings);
            Assert.Equal(3_000_000m, h.FaceValue);                   // 4M - 1M
            Assert.Equal(3_000_000m, h.AcquisitionCost);             // 4M - proRata(1M/4M*4M = 1M)
            Assert.Equal(-8_863m, h.TradeAccruedInterest);           // 1,000 - 9,863
        }

        [Fact]
        public async Task Buy_PostSellAsync_GrowsTreasuryPremiumAndDiscountByRatio()
        {
            // sub totals: face 10M, premium 200k, discount 100k; 1M face → ratio 0.1
            _existingHolding = BuildHolding(2_000_000m, 2_000_000m); // Buy routes to PostSellAsync (reduction) → needs a position (§5.2)
            await Approve(Model(BookingTransactionType.Buy));

            var t = Assert.Single(_updatedTreasury);
            Assert.Equal(20_000m, t.Premium);   // 0 + (200k * 0.1)
            Assert.Equal(10_000m, t.Discount);  // 0 + (100k * 0.1)
        }

        // ════════════════════════════════════════════════════════════════════════
        // Sell — happy path & state changes
        // ════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Sell_ExistingHolding_DispatchesToPostBuy_AccumulatesHolding_ShrinksTreasury_PostsBuyJournal_DebitsSubAccount()
        {
            _existingHolding = BuildHolding(faceValue: 3_000_000m, acquisitionCost: 3_000_000m, accrued: 30_000m);

            await Approve(Model(BookingTransactionType.Sell));

            Assert.Equal(TradeDirection.Sell, _addedTx.TradeDirection); // set before dispatch, unaffected by crossed routing

            // Sell is routed through PostBuyAsync, so the holding ACCUMULATES as if the customer bought
            var h = Assert.Single(_updatedHoldings);
            Assert.Equal(4_000_000m, h.FaceValue);                   // 3M + 1M
            Assert.Equal(4_000_000m, h.AcquisitionCost);             // 3M + calc.CleanValue(1M)
            Assert.Equal(39_863m, h.TradeAccruedInterest);           // 30,000 + 9,863

            // Treasury shrinks, as if it sold the position to the customer
            var t = Assert.Single(_updatedTreasury);
            Assert.Equal(9_000_000m, t.FaceValue);                   // 10M - 1M

            // CustomerTrade_Buy journal fires for a Sell request under the crossed dispatch
            _accountEntry.Verify(a => a.CustomerTrade_Buy(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), Portfolio_Type_Category.FVPL,
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()), Times.Once);

            // Sub-account sign still follows model.BookingTransactionType (Sell), not the Post*Async chosen
            var sa = Assert.Single(_updatedSubAccounts);
            Assert.Equal(4_000_000m, sa.Amount);                     // 5M - 1M
        }

        [Fact]
        public async Task Sell_NoExistingHolding_DispatchesToPostBuy_CreatesNewActiveHolding()
        {
            _existingHolding = null;

            await Approve(Model(BookingTransactionType.Sell));

            // No prior holding, so PostBuyAsync's UpsertHoldingAsync creates a real active holding
            var h = Assert.Single(_addedHoldings);
            Assert.Equal(1_000_000m, h.FaceValue);
            Assert.Equal(1_000_000m, h.AcquisitionCost);
            Assert.Equal(9_863m, h.TradeAccruedInterest);
            Assert.Equal(ProductState.Active, h.Status);
        }

        [Fact]
        public async Task Buy_FullDisposal_DispatchesToPostSell_InactivatesHoldingAndZeroesBalances()
        {
            // A Buy is routed through PostSellAsync's holding-reduction branch, so selling the
            // entire existing position down to zero inactivates it — exactly like a real full disposal.
            _existingHolding = BuildHolding(faceValue: 1_000_000m, acquisitionCost: 1_000_000m, accrued: 9_863m);

            await Approve(Model(BookingTransactionType.Buy));

            var h = Assert.Single(_updatedHoldings);
            Assert.Equal(0m, h.FaceValue);
            Assert.Equal(0m, h.AcquisitionCost);
            Assert.Equal(0m, h.TradeAccruedInterest);
            Assert.Equal(ProductState.Inactive, h.Status);
        }

            // Rejected before any state change / CAMS call: no holding created or mutated.
            Assert.Empty(_addedHoldings);
            Assert.Empty(_updatedHoldings);
        }

        [Fact]
        public async Task Sell_ExceedingHeldFaceValue_IsRejected_NoShortSelling()
        {
            // Holds 500k but the trade sells 1,000,000 → would go short, must be blocked (doc §5.2).
            _existingHolding = BuildHolding(faceValue: 500_000m, acquisitionCost: 500_000m);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => Approve(Model(BookingTransactionType.Sell)));

            Assert.Contains("exceeds the customer's held face value", ex.Message);
            Assert.Empty(_updatedHoldings);
        }

>>>>>>>>> Temporary merge branch 2
        // ════════════════════════════════════════════════════════════════════════
        // GetHoldingsAsync
        // ════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task GetHoldingsAsync_ReturnsActiveHoldingsForCustomer()
        {
            var expected = new List<CustomerSecuritiesHolding> { BuildHolding(1_000_000m, 1_000_000m) };
            _holdingRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<CustomerSecuritiesHolding, bool>>>()))
                .ReturnsAsync(expected);

            var result = await _service.GetHoldingsAsync("CUST-123");

            Assert.True(result.Succeeded);
            Assert.Same(expected, result.Data);
        }

        private CustomerSecuritiesHolding BuildHolding(decimal faceValue, decimal acquisitionCost, decimal accrued = 0m)
            => new CustomerSecuritiesHolding
            {
                CustomerId = "CUST-123",
                InstrumentId = _productId,
                SecurityCategory = Security_Category.FGN_Bonds,
                FaceValue = faceValue,
                AcquisitionCost = acquisitionCost,
                TradeAccruedInterest = accrued,
                Status = ProductState.Active
            };
    }
}
