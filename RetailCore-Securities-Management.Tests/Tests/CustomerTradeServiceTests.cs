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
    /// CASA trade direction is switched once, at approval: an incoming BUY is processed as a SELL
    /// and an incoming SELL as a BUY (doc §5.2). Everything downstream then follows the switched
    /// type — validations, calculations, holding / treasury / sub-account updates and the CAMS
    /// journal. BookingTransactionType and TradeDirection keep the FE (treasury-side) value;
    /// CustomerTransactionType holds the customer's side (the switched type). So an "IncomingBuy_*" test runs the PostSellAsync path
    /// (holding reduces — no short selling — treasury grows, sub-account debited,
    /// CustomerTrade_Sell journal) and an "IncomingSell_*" test runs the PostBuyAsync path (holding
    /// accumulates, treasury shrinks, sub-account credited, CustomerTrade_Buy journal).
    /// SettleDeferredTradeAsync takes a trade carrying the FE type and applies the same switch, so
    /// its tests are written in terms of the effective direction (see DeferredTrade).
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

        // Wired defaults (a valid settled trade); individual tests mutate one field to hit a branch.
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
            _portfolio = new CustomerPortfolio { Id = _cpId, CustomerId = "CUST-123",AccountNumber = "00" };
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
            _subAccount = new SubAccount { Id = _subAccountId, Amount = 5_000_000m, Name = "SubAcct", Currency = "NGN", AccountNumber = "00" };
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
            _securityBookingRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _treasury);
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

        // type is the INCOMING request direction; the service switches it once at approval.
        // The default (incoming Sell → processed as Buy) needs no pre-existing customer holding,
        // so it is the valid baseline; tests exercising the Sell path seed _existingHolding.
        private NewBookingModel Model(BookingTransactionType type = BookingTransactionType.Sell, DateOnly? valueDate = null)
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
                CustomerAccountNo = "00"
            };

        private static SecurityBookingRequest Request(NewBookingModel model, string createdById = "maker-1")
            => new SecurityBookingRequest
            {
                Id = Guid.NewGuid(),
                Created_By = "Maker",
                Created_By_Id = createdById,
                MetaInfo = model is null ? null : JsonSerializer.Serialize(model,
                    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }),
                CustomerAccountNumber = model?.CustomerAccountNo,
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
        public async Task IncomingSell_ProcessedAsBuy_SubPortfolioNotActive_Throws()
        {
            _sub.Status = SubPortfolioStatus.Inactive;
            Assert.Contains("is not active", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Sell))));
        }

        [Fact]
        public async Task IncomingSell_ProcessedAsBuy_InsufficientTreasuryFace_Throws()
        {
            _treasury.FaceValue = 500_000m; // less than the 1,000,000 the customer takes from treasury
            Assert.Contains("insufficient face value", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Sell))));
        }

        [Fact]
        public async Task IncomingBuy_ProcessedAsSell_SubPortfolioNotActive_Throws()
        {
            _sub.Status = SubPortfolioStatus.Inactive;
            Assert.Contains("is not active", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Buy))));
        }

        [Fact]
        public async Task IncomingBuy_ProcessedAsSell_InsufficientTreasuryFace_IsNotChecked()
        {
            // The treasury-sufficiency guard belongs to the effective Buy path only. An incoming
            // Buy is processed as a Sell (treasury grows), so a thin treasury booking must not block it.
            _treasury.FaceValue = 500_000m;
            _existingHolding = BuildHolding(faceValue: 2_000_000m, acquisitionCost: 2_000_000m);

            await Approve(Model(BookingTransactionType.Buy));

            Assert.NotNull(_addedTx);
        }

        [Fact]
        public async Task SubAccountNotFound_Throws()
        {
            _subAccount = null;
            Assert.Contains("Sub Account not found", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Sell))));
        }

        [Fact]
        public async Task IncomingBuy_ProcessedAsSell_InsufficientSubAccountBalance_Throws()
        {
            _subAccount.Amount = 100m; // far less than the 1,000,000 the effective sell reduces it by
            _existingHolding = BuildHolding(faceValue: 2_000_000m, acquisitionCost: 2_000_000m);
            Assert.Contains("Insufficient balance", await ThrowsMessage(() => Approve(Model(BookingTransactionType.Buy))));
        }

        // ════════════════════════════════════════════════════════════════════════
        // The switch itself — BookingTransactionType and TradeDirection keep the FE
        // (treasury-side) value; CustomerTransactionType is the customer's side
        // ════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task IncomingBuy_TreasuryBuy_CustomerSell()
        {
            _existingHolding = BuildHolding(faceValue: 2_000_000m, acquisitionCost: 2_000_000m);

            await Approve(Model(BookingTransactionType.Buy));

            Assert.Equal(BookingTransactionType.Buy, _addedTx.BookingTransactionType);   // treasury
            Assert.Equal(TradeDirection.Buy, _addedTx.TradeDirection);                   // treasury
            Assert.Equal(BookingTransactionType.Sell, _addedTx.CustomerTransactionType); // customer
        }

        [Fact]
        public async Task IncomingSell_TreasurySell_CustomerBuy()
        {
            await Approve(Model(BookingTransactionType.Sell));

            Assert.Equal(BookingTransactionType.Sell, _addedTx.BookingTransactionType);  // treasury
            Assert.Equal(TradeDirection.Sell, _addedTx.TradeDirection);                  // treasury
            Assert.Equal(BookingTransactionType.Buy, _addedTx.CustomerTransactionType);  // customer
        }

        [Fact]
        public async Task Approve_GeneratesJournalPostingReference_SameFormatAsCounterparty()
        {
            // Same shape as SecurityBookingRequestService.GenerateJournalPostId's counterparty format:
            // {InstrumentType}-{TxnTypeCode}-{BearingTypeCode}-{initials}-{yyyyMMddHHmmss}. Previously
            // CustomerTradeService never set this at all, leaving the column null for every CASA trade.
            _portfolio = new CustomerPortfolio { Id = _cpId, CustomerId = "CUST-123", AccountNumber = "00", AccountName = "Stanbic IBTC Bank" };

            // Incoming Sell -> CASA direction reversal -> processed as Buy ("B").
            await Approve(Model(BookingTransactionType.Sell));

            Assert.NotNull(_addedTx.JournalPostingReference);
            Assert.Matches(@"^FGN_Bonds-B-IB-SIB-\d{14}$", _addedTx.JournalPostingReference);
        }

        [Fact]
        public async Task SwitchedTradeRef_FollowsSwitchedType()
        {
            _existingHolding = BuildHolding(faceValue: 2_000_000m, acquisitionCost: 2_000_000m);

            await Approve(Model(BookingTransactionType.Buy));

            // Incoming Buy was switched to Sell, so the trade reference carries SELL.
            _accountEntry.Verify(a => a.CustomerTrade_Sell(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), It.IsAny<Portfolio_Type_Category>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(), It.IsAny<bool>(),
                It.IsAny<string>(), It.Is<string>(r => r.StartsWith("CT-SELL-")),
                It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()), Times.Once);
        }

        // ════════════════════════════════════════════════════════════════════════
        // Incoming Sell → processed as Buy (dispatches to PostBuyAsync)
        // ════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task IncomingSell_FutureValueDate_MarksTransactionUnsettled()
        {
            await Approve(Model(BookingTransactionType.Sell, valueDate: _today.AddDays(3)));

            Assert.True(_addedTx.IsFutureTransaction);
            Assert.Equal(SettlementStatus.UnSettled, _addedTx.SettlementStatus);
            Assert.Null(_addedTx.SettleDate);
        }

        [Fact]
        public async Task IncomingSell_FutureValueDate_DoesNotPostJournalOrMutatePositions()
        {
            // The bug this guards against: a future-dated CASA trade must not be posted/settled
            // before its value date. Only the read-only treasury-booking lookup (for
            // SecurityBookingId) and the sub-account balance check should happen — no GL call,
            // no treasury/holding/sub-account mutation, no holding created.
            await Approve(Model(BookingTransactionType.Sell, valueDate: _today.AddDays(3)));

            Assert.True(_addedTx.IsCompleted);
            Assert.False(_addedTx.IsJournalPosted);
            Assert.True(_addedTx.IsCasaCustomerTrade);
            Assert.Equal(_treasury.Id, _addedTx.SecurityBookingId);

            _accountEntry.Verify(a => a.CustomerTrade_Buy(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), It.IsAny<Portfolio_Type_Category>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(),
                It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()), Times.Never);
            Assert.Empty(_updatedTreasury);
            Assert.Empty(_addedHoldings);
            Assert.Empty(_updatedHoldings);
            Assert.Empty(_updatedSubAccounts);
        }

        [Fact]
        public async Task IncomingSell_NoExistingHolding_PostBuyAsync_CreatesNewActiveHolding()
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
        public async Task IncomingSell_ExistingHolding_PostBuyAsync_AccumulatesHoldingProRata()
        {
            _existingHolding = BuildHolding(faceValue: 4_000_000m, acquisitionCost: 4_000_000m, accrued: 1_000m);

            await Approve(Model(BookingTransactionType.Sell));

            Assert.Empty(_addedHoldings);                            // updated, not created
            var h = Assert.Single(_updatedHoldings);
            Assert.Equal(5_000_000m, h.FaceValue);                   // 4M + 1M
            Assert.Equal(5_000_000m, h.AcquisitionCost);             // 4M + calc.CleanValue(1M)
            Assert.Equal(10_863m, h.TradeAccruedInterest);           // 1,000 + 9,863
        }

        [Fact]
        public async Task IncomingSell_PostBuyAsync_ShrinksTreasuryFaceAndPremiumAndDiscountByRatio()
        {
            // sub totals: face 10M, premium 200k, discount 100k; 1M face → ratio 0.1
            await Approve(Model(BookingTransactionType.Sell));

            var t = Assert.Single(_updatedTreasury);
            Assert.Equal(9_000_000m, t.FaceValue); // 10M - 1M
            Assert.Equal(-20_000m, t.Premium);     // 0 - (200k * 0.1)
            Assert.Equal(-10_000m, t.Discount);    // 0 - (100k * 0.1)
        }

        [Fact]
        public async Task IncomingSell_LinksTransactionToTreasuryBooking_SoTradeSurfacesInDrilldown() // SEC-236
        {
            await Approve(Model(BookingTransactionType.Sell));

            // The counter-party leg's transaction is anchored to the treasury booking (not left orphaned as
            // Guid.Empty), so its trade row + GL appear on the Overview V2 Instrument → Trade drill-down.
            Assert.Equal(_treasury.Id, _addedTx.SecurityBookingId);
            Assert.NotEqual(Guid.Empty, _addedTx.SecurityBookingId);
        }

        [Fact]
        public async Task IncomingSell_ExistingHolding_PostsBuyJournal_CreditsSubAccount()
        {
            _existingHolding = BuildHolding(faceValue: 3_000_000m, acquisitionCost: 3_000_000m, accrued: 30_000m);

            await Approve(Model(BookingTransactionType.Sell));

            Assert.Equal(TradeDirection.Sell, _addedTx.TradeDirection); // FE value, not switched

            // The incoming Sell was switched to a Buy, so PostBuyAsync posts the straight Buy journal.
            _accountEntry.Verify(a => a.CustomerTrade_Buy(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), Portfolio_Type_Category.FVPL,
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(),
                It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()), Times.Once);

            // Sub-account is credited for the effective Buy
            var sa = Assert.Single(_updatedSubAccounts);
            Assert.Equal(6_000_000m, sa.Amount); // 5M + 1M
        }

        // ════════════════════════════════════════════════════════════════════════
        // Incoming Buy → processed as Sell (dispatches to PostSellAsync)
        // ════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task IncomingBuy_FutureValueDate_DoesNotPostJournalOrMutatePositions()
        {
            _existingHolding = BuildHolding(faceValue: 2_000_000m, acquisitionCost: 2_000_000m);

            await Approve(Model(BookingTransactionType.Buy, valueDate: _today.AddDays(3)));

            Assert.True(_addedTx.IsFutureTransaction);
            Assert.Equal(SettlementStatus.UnSettled, _addedTx.SettlementStatus);
            Assert.True(_addedTx.IsCompleted);
            Assert.False(_addedTx.IsJournalPosted);
            Assert.True(_addedTx.IsCasaCustomerTrade);
            Assert.Equal(_treasury.Id, _addedTx.SecurityBookingId);

            _accountEntry.Verify(a => a.CustomerTrade_Sell(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), It.IsAny<Portfolio_Type_Category>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(), It.IsAny<bool>(),
                It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()), Times.Never);
            Assert.Empty(_updatedTreasury);
            Assert.Empty(_updatedHoldings);
            Assert.Empty(_updatedSubAccounts);
        }

        [Fact]
        public async Task IncomingBuy_FutureValueDate_NoActiveHolding_StillRejected_NoShortSelling()
        {
            // The future path still runs EnsureCustomerHoldingSufficiencyAsync before deferring,
            // so a naked short is rejected at approval time rather than silently deferred.
            _existingHolding = null;

            var msg = await ThrowsMessage(
                () => Approve(Model(BookingTransactionType.Buy, valueDate: _today.AddDays(3))));

            Assert.Contains("short selling is not allowed", msg);
            Assert.Null(_addedTx);
        }

        [Fact]
        public async Task IncomingBuy_LinksTransactionToTreasuryBooking_SoTradeSurfacesInDrilldown() // SEC-236
        {
            _existingHolding = BuildHolding(faceValue: 2_000_000m, acquisitionCost: 2_000_000m);

            await Approve(Model(BookingTransactionType.Buy));

            Assert.Equal(_treasury.Id, _addedTx.SecurityBookingId);
            Assert.NotEqual(Guid.Empty, _addedTx.SecurityBookingId);
        }

        [Fact]
        public async Task IncomingBuy_NoExistingHolding_IsRejected_NoShortSelling()
        {
            // Incoming Buy is switched to a Sell and routed through PostSellAsync (the
            // holding-reduction path). With no existing holding this is a naked short, which
            // doc §5.2 forbids — it must be rejected, NOT seeded as an inactive placeholder.
            // Nothing is posted.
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
        public async Task IncomingBuy_ExceedingHeldFaceValue_IsRejected_NoShortSelling()
        {
            // Holds 500k but the switched Sell would reduce by 1M → would go short, must be
            // blocked (doc §5.2). Nothing posted.
            _existingHolding = BuildHolding(faceValue: 500_000m, acquisitionCost: 500_000m);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => Approve(Model(BookingTransactionType.Buy)));

            Assert.Contains("exceeds the customer's held face value", ex.Message);
            Assert.Empty(_updatedHoldings);
            Assert.Empty(_updatedTreasury);
        }

        [Fact]
        public async Task IncomingBuy_ExistingHolding_PostSellAsync_ReducesHoldingProRata_GrowsTreasury_PostsSellJournal_DebitsSubAccount()
        {
            _existingHolding = BuildHolding(faceValue: 3_000_000m, acquisitionCost: 3_000_000m, accrued: 30_000m);

            await Approve(Model(BookingTransactionType.Buy));

            Assert.Equal(TradeDirection.Buy, _addedTx.TradeDirection); // FE value, not switched

            var h = Assert.Single(_updatedHoldings);
            Assert.Equal(2_000_000m, h.FaceValue);                   // 3M - 1M
            Assert.Equal(2_000_000m, h.AcquisitionCost);             // 3M - proRata(1M/3M*3M = 1M)
            Assert.Equal(20_137m, h.TradeAccruedInterest);           // 30,000 - 9,863
            Assert.Equal(ProductState.Active, h.Status);

            // Treasury grows, as if it bought the position back from the customer
            var t = Assert.Single(_updatedTreasury);
            Assert.Equal(11_000_000m, t.FaceValue); // 10M + 1M
            Assert.Equal(20_000m, t.Premium);       // 0 + (200k * 0.1)
            Assert.Equal(10_000m, t.Discount);      // 0 + (100k * 0.1)

            // The incoming Buy was switched to a Sell, so PostSellAsync posts the straight Sell
            // journal, realising against the disposed holding's cost basis (proRata 1M).
            _accountEntry.Verify(a => a.CustomerTrade_Sell(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), Portfolio_Type_Category.FVPL,
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                1_000_000m, It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(), true,
                It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()), Times.Once);

            // Sub-account is debited for the effective Sell
            var sa = Assert.Single(_updatedSubAccounts);
            Assert.Equal(4_000_000m, sa.Amount); // 5M - 1M
        }

        [Fact]
        public async Task IncomingBuy_FullDisposal_InactivatesHoldingAndZeroesBalances()
        {
            // The switched Sell disposes of the entire existing position down to zero → inactivates it.
            _existingHolding = BuildHolding(faceValue: 1_000_000m, acquisitionCost: 1_000_000m, accrued: 9_863m);

            await Approve(Model(BookingTransactionType.Buy));

            var h = Assert.Single(_updatedHoldings);
            Assert.Equal(0m, h.FaceValue);
            Assert.Equal(0m, h.AcquisitionCost);
            Assert.Equal(0m, h.TradeAccruedInterest);
            Assert.Equal(ProductState.Inactive, h.Status);
        }

        // ════════════════════════════════════════════════════════════════════════
        // SettleDeferredTradeAsync — the EOD-side counterpart of the future-dated tests above
        // ════════════════════════════════════════════════════════════════════════

        // type is the EFFECTIVE (customer-side) direction, persisted on CustomerTransactionType;
        // BookingTransactionType and TradeDirection carry the FE / treasury value, i.e. the opposite.
        private SecurityTransaction DeferredTrade(BookingTransactionType type, DateOnly valueDate)
        {
            var feType = type == BookingTransactionType.Buy ? BookingTransactionType.Sell : BookingTransactionType.Buy;
            return new SecurityTransaction
            {
                SecurityBookingId = _treasury.Id,
                SecurityBookingRequestId = Guid.NewGuid(),
                BookingType = BookingType.Customer,
                BookingTransactionType = feType,
                CustomerTransactionType = type,
                TradeDirection = feType == BookingTransactionType.Buy ? TradeDirection.Buy : TradeDirection.Sell,
                FaceValue = 1_000_000m,
                BookValue = 1_000_000m,        // stood in for calc.CleanValue at booking time
                AccruedInterest = 9_863m,
                Consideration = 1_009_863m,
                ValueDate = valueDate,
                CustomerPortfolioId = _cpId.ToString(),
                SubAccountId = _subAccountId.ToString(),
                CustomerAccountNumber = "00",
                IsCasaCustomerTrade = true,
                IsCompleted = true,
                IsJournalPosted = false,
                IsFutureTransaction = true,
                SettlementStatus = SettlementStatus.UnSettled
            };
        }

        [Fact]
        public async Task SettleDeferredTradeAsync_Buy_PostsJournalAndMutatesTreasuryAndHolding()
        {
            var trade = DeferredTrade(BookingTransactionType.Buy, _today.AddDays(3));

            await _service.SettleDeferredTradeAsync(trade, User(), "token");

            Assert.True(trade.IsJournalPosted);
            // Persisted twice: once for the position mutation, once for the EIR_Recompute_Flag
            // update at the end of SettleDeferredTradeAsync — both writes target the same booking.
            var t = _updatedTreasury.Last();
            Assert.Equal(9_000_000m, t.FaceValue); // same shrink as the immediate-path test
            var h = Assert.Single(_addedHoldings);
            Assert.Equal(1_000_000m, h.FaceValue);
            _accountEntry.Verify(a => a.CustomerTrade_Buy(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), Portfolio_Type_Category.FVPL,
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(),
                It.IsAny<string>(), It.IsAny<string>(),
                trade, It.IsAny<AppUser>(), It.IsAny<string>()), Times.Once);
            var sa = Assert.Single(_updatedSubAccounts);
            Assert.Equal(6_000_000m, sa.Amount); // 5M + 1M, same as the immediate-path buy
        }

        [Fact]
        public async Task SettleDeferredTradeAsync_SwitchesFeSellToBuy_WithoutMutatingPersistedType()
        {
            // The persisted trade carries the FE Sell on every type field. Settlement applies the
            // CASA switch itself: it shrinks treasury and posts the Buy journal, never the Sell path,
            // and leaves the persisted FE values untouched.
            var trade = DeferredTrade(BookingTransactionType.Buy, _today.AddDays(3));

            await _service.SettleDeferredTradeAsync(trade, User(), "token");

            Assert.Equal(BookingTransactionType.Sell, trade.BookingTransactionType); // FE value untouched
            Assert.Equal(TradeDirection.Sell, trade.TradeDirection);
            Assert.Equal(9_000_000m, _updatedTreasury.Last().FaceValue);
            _accountEntry.Verify(a => a.CustomerTrade_Sell(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), It.IsAny<Portfolio_Type_Category>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(), It.IsAny<bool>(),
                It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task SettleDeferredTradeAsync_Sell_PostsJournalAndReducesHolding()
        {
            _existingHolding = BuildHolding(faceValue: 2_000_000m, acquisitionCost: 2_000_000m);
            var trade = DeferredTrade(BookingTransactionType.Sell, _today.AddDays(3));

            await _service.SettleDeferredTradeAsync(trade, User(), "token");

            Assert.True(trade.IsJournalPosted);
            var h = Assert.Single(_updatedHoldings);
            Assert.Equal(1_000_000m, h.FaceValue); // 2M - 1M
            var t = _updatedTreasury.Last();
            Assert.Equal(11_000_000m, t.FaceValue); // 10M + 1M
            _accountEntry.Verify(a => a.CustomerTrade_Sell(
                It.IsAny<CustomerTradeGLMapping>(), It.IsAny<PortfolioCategory>(), Portfolio_Type_Category.FVPL,
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<(decimal, decimal)>(), true,
                It.IsAny<string>(), It.IsAny<string>(),
                trade, It.IsAny<AppUser>(), It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task SettleDeferredTradeAsync_Sell_NoLongerSufficientHolding_Throws()
        {
            // Holding sufficiency is re-checked at settlement time too (state may have moved
            // between approval and value date), not just replayed from the approval-time check.
            _existingHolding = BuildHolding(faceValue: 500_000m, acquisitionCost: 500_000m);
            var trade = DeferredTrade(BookingTransactionType.Sell, _today.AddDays(3));

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.SettleDeferredTradeAsync(trade, User(), "token"));

            Assert.Contains("short selling is not allowed", ex.Message);
            Assert.False(trade.IsJournalPosted);
        }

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
                Status = ProductState.Active, 
            };
    }
}
