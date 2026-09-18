using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using RetailCore_Securities_Management.Service.Features.ProductFeature;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for ProductService — product/instrument creation, edit, activation/deactivation
    /// (maker-checker). Real logic runs; the product + request repositories, the product-code DB
    /// sequence, the security-booking repository and the activity log are mocked.
    ///
    /// Covers the name/maturity uniqueness guards, the draft path, the non-super InReview path, the
    /// super auto-approve path (product created Active with generated Security identifiers), the
    /// edit-not-found guard, and the activation/deactivation guards + super approvals.
    /// </summary>
    public class ProductServiceTests
    {
        private readonly Mock<IGenericRepository<Product>> _repo = new();
        private readonly Mock<IGenericRepository<ProductRequest>> _repoRequest = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmInstrumentRepo = new();
        private readonly Mock<IProductActivityLog> _log = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();

        private readonly ProductService _service;

        private readonly List<Product> _existing = new();
        private Product _productById;
        private ProductRequest _requestById;
        private ProductRequest _pendingRequest;   // for the "already pending" guard
        private SecurityBooking _hasBooking;       // for edit identifier-freeze branch

        private readonly List<Product> _addedProducts = new();
        private readonly List<Product> _updatedProducts = new();
        private readonly List<ProductRequest> _savedRequests = new();

        public ProductServiceTests()
        {
            _service = new ProductService(_repo.Object, _repoRequest.Object, _mtmInstrumentRepo.Object, _log.Object, _bookingRepo.Object);

            _mtmInstrumentRepo.Setup(r => r.AddAsync(It.IsAny<MarkToMarketInstrument>())).ReturnsAsync((MarkToMarketInstrument m) => m);

            _repo.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<Product, bool>>>(),
                    It.IsAny<Func<IQueryable<Product>, IOrderedQueryable<Product>>>(),
                    It.IsAny<Expression<Func<Product, object>>[]>()))
                .ReturnsAsync(() => _existing.AsQueryable());
            _repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _productById);
            _repoRequest.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _requestById);
            _repoRequest.Setup(r => r.GetBy(It.IsAny<Expression<Func<ProductRequest, bool>>>())).ReturnsAsync(() => _pendingRequest);
            _bookingRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBooking, bool>>>())).ReturnsAsync(() => _hasBooking);

            _repo.Setup(r => r.AddAsync(It.IsAny<Product>()))
                .Callback<Product>(p => _addedProducts.Add(p)).ReturnsAsync((Product p) => p);
            _repo.Setup(r => r.UpdateAsync(It.IsAny<Product>()))
                .Callback<Product>(p => _updatedProducts.Add(p)).Returns(Task.CompletedTask);
            _repoRequest.Setup(r => r.AddAsync(It.IsAny<ProductRequest>()))
                .Callback<ProductRequest>(r2 => _savedRequests.Add(r2)).ReturnsAsync((ProductRequest r2) => r2);
            _repoRequest.Setup(r => r.UpdateAsync(It.IsAny<ProductRequest>()))
                .Callback<ProductRequest>(r2 => _savedRequests.Add(r2)).Returns(Task.CompletedTask);
            _log.Setup(l => l.AddLog(It.IsAny<NewProductActivityLogModel>())).Returns(Task.CompletedTask);

            // Product-code sequence used only on the super auto-approve creation path.
            _repo.Setup(r => r.ExecuteSqlCommandAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            _repo.Setup(r => r.ExecuteScalarAsync<long>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(1L);
        }

        private static NewProductModel Model(bool draft = false, string name = "FGN Bond 2030")
            => new NewProductModel
            {
                ProductName = name,
                InstrumentName = "FGN Bond",
                ProductType = ProductType.InterestBearing,
                IssueDate = new DateOnly(2026, 1, 1),
                MaturityDate = new DateOnly(2030, 1, 1),
                FirstSettlementDate = new DateOnly(2026, 1, 2),
                CountBasis = CountBasis.Actual_365,
                CouponRate = 12m,
                CouponFrequency = SecurityPurchaseIntervals.SemiAnnually,
                InterestBearingInstrumentType = Security_Category.FGN_Bonds,
                IsDraft = draft
            };

        private static AppUser User(bool super = false)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), // RequestMapping / Deactivation do Guid.Parse
                new Claim(ClaimTypes.Name, "Maker"),
                new Claim("branch", "BR01"),
                new Claim("branch_name", "Main"),
                new Claim("is_super", super ? "true" : "false"),
            };
            return new AppUser(new ClaimsPrincipal(new ClaimsIdentity(claims)));
        }

        // ── Name / maturity uniqueness ────────────────────────────────────────────────

        [Fact]
        public async Task VerifyName_NoDuplicate_Available()
            => Assert.True((await _service.VerifyName(new VerifyNameModel { ProductName = "New" })).Succeeded);

        [Fact]
        public async Task VerifyName_Duplicate_Throws()
        {
            _existing.Add(new Product { Id = Guid.NewGuid() });
            await Assert.ThrowsAsync<ValidationException>(() => _service.VerifyName(new VerifyNameModel { ProductName = "Dup" }));
        }

        [Fact]
        public async Task VerifyName_ExcludesSelfById()
        {
            var id = Guid.NewGuid();
            _existing.Add(new Product { Id = id });
            Assert.True((await _service.VerifyName(new VerifyNameModel { ProductName = "Dup", ProductId = id })).Succeeded);
        }

        [Fact]
        public async Task VerifyMaturityDate_Duplicate_Throws()
        {
            _existing.Add(new Product { Id = Guid.NewGuid() });
            await Assert.ThrowsAsync<ValidationException>(() => _service.VerifyMaturityDate(
                new VerifyMaturityDateModel { ProductName = "X", MaturityDate = new DateOnly(2030, 1, 1) }));
        }

        // ── Create ────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task AddProduct_NonSuper_NonDraft_SubmitsForReview_WithoutCreatingProduct()
        {
            await _service.AddProduct(Model(), User(super: false));

            Assert.Empty(_addedProducts);
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.InReview);
        }

        [Fact]
        public async Task AddProduct_Super_NonDraft_CreatesActiveProduct_WithGeneratedIdentifiers()
        {
            await _service.AddProduct(Model(), User(super: true));

            var product = Assert.Single(_addedProducts);
            Assert.Equal(ProductState.Active, product.State);
            Assert.Equal("FGN Bond 2030", product.ProductName);
            Assert.False(string.IsNullOrWhiteSpace(product.SecurityName)); // generated at approval
            Assert.False(string.IsNullOrWhiteSpace(product.SecurityCode));
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.Approved);
        }

        [Fact]
        public async Task AddProduct_Super_NonDraft_InterestBearing_DoesNotSeedMtmInstrument()
        {
            await _service.AddProduct(Model(), User(super: true));

            Assert.Single(_addedProducts);
            _mtmInstrumentRepo.Verify(r => r.AddAsync(It.IsAny<MarkToMarketInstrument>()), Times.Never);
        }

        [Fact]
        public async Task AddProduct_Super_NonDraft_NonInterestBearing_DoesNotSeedMtmInstrument()
        {
            var model = Model();
            model.ProductType = ProductType.NonInterestBearing;

            await _service.AddProduct(model, User(super: true));

            _mtmInstrumentRepo.Verify(r => r.AddAsync(It.IsAny<MarkToMarketInstrument>()), Times.Never);
        }

        [Fact]
        public async Task AddProduct_NonSuper_NonDraft_DoesNotSeedMtmInstrument()
        {
            // Not yet approved — no product exists yet to seed an instrument for.
            await _service.AddProduct(Model(), User(super: false));

            _mtmInstrumentRepo.Verify(r => r.AddAsync(It.IsAny<MarkToMarketInstrument>()), Times.Never);
        }

        [Fact]
        public async Task AddProduct_Draft_SavesDraft_WithoutVerifyNameOrProduct()
        {
            _existing.Add(new Product { Id = Guid.NewGuid() }); // a dup exists, but drafts skip VerifyName
            await _service.AddProduct(Model(draft: true), User(super: false));

            Assert.Empty(_addedProducts);
            Assert.Single(_savedRequests.Distinct());
        }

        [Fact]
        public async Task AddProduct_NonDraft_DuplicateName_Throws()
        {
            _existing.Add(new Product { Id = Guid.NewGuid() });
            await Assert.ThrowsAsync<ValidationException>(() => _service.AddProduct(Model(), User(super: false)));
        }

        // ── Edit ────────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task EditProduct_NotFound_Throws()
        {
            _productById = null;
            await Assert.ThrowsAsync<ValidationException>(() => _service.EditProduct(Guid.NewGuid(), Model(), User(super: false)));
        }

        [Fact]
        public async Task EditProduct_ExistingProduct_NonSuper_SubmitsForReview()
        {
            var id = Guid.NewGuid();
            _productById = new Product { Id = id, ProductName = "Old", SecurityName = "SEC", SecurityCode = "CODE" };

            await _service.EditProduct(id, Model(), User(super: false));

            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.InReview);
            Assert.Empty(_updatedProducts);
        }

        // ── Deactivation / Activation ─────────────────────────────────────────────────────

        [Fact]
        public async Task Deactivation_ProductNotFound_Throws()
        {
            _productById = null;
            await Assert.ThrowsAsync<ValidationException>(() => _service.Deactivation(
                new DeactivationRequestModel { ProductId = Guid.NewGuid() }, User()));
        }

        [Fact]
        public async Task Deactivation_AlreadyInactive_Throws()
        {
            _productById = new Product { Id = Guid.NewGuid(), State = ProductState.Inactive };
            await Assert.ThrowsAsync<ValidationException>(() => _service.Deactivation(
                new DeactivationRequestModel { ProductId = _productById.Id }, User()));
        }

        [Fact]
        public async Task Deactivation_PendingRequestExists_Throws()
        {
            _productById = new Product { Id = Guid.NewGuid(), State = ProductState.Active };
            _pendingRequest = new ProductRequest { Id = Guid.NewGuid() };
            await Assert.ThrowsAsync<ValidationException>(() => _service.Deactivation(
                new DeactivationRequestModel { ProductId = _productById.Id }, User()));
        }

        [Fact]
        public async Task Deactivation_Super_SetsInactiveAndApproves()
        {
            _productById = new Product { Id = Guid.NewGuid(), State = ProductState.Active, ProductName = "P" };

            await _service.Deactivation(new DeactivationRequestModel { ProductId = _productById.Id }, User(super: true));

            Assert.Equal(ProductState.Inactive, _productById.State);
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.Approved);
        }

        [Fact]
        public async Task Activation_AlreadyActive_Throws()
        {
            _productById = new Product { Id = Guid.NewGuid(), State = ProductState.Active };
            await Assert.ThrowsAsync<ValidationException>(() => _service.Activation(_productById.Id, "meta", User()));
        }

        [Fact]
        public async Task Activation_Super_SetsActiveAndApproves()
        {
            _productById = new Product { Id = Guid.NewGuid(), State = ProductState.Inactive, ProductName = "P" };

            await _service.Activation(_productById.Id, "meta", User(super: true));

            Assert.Equal(ProductState.Active, _productById.State);
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.Approved);
        }

        // ── Matured product visibility ──────────────────────────────────────────────
        // The maturity EOD job now sets a fully matured product's State to Inactive going
        // forward, but products that matured before that change still carry the old
        // ProductState.Matured value in the database — these must stay visible rather than
        // being permanently hidden from the catalog and its stats.

        [Fact]
        public async Task GetProducts_IncludesMaturedProducts()
        {
            _existing.Add(new Product { Id = Guid.NewGuid(), ProductName = "Old Matured Bond", State = ProductState.Matured });

            var result = await _service.GetProducts(new GetProductFilters(), User());

            Assert.Contains(result.Results, p => p.State == ProductState.Matured);
        }

        [Fact]
        public async Task GetProductStats_CountsMaturedUnderInactiveBucket()
        {
            _existing.Add(new Product { Id = Guid.NewGuid(), State = ProductState.Active });
            _existing.Add(new Product { Id = Guid.NewGuid(), State = ProductState.Inactive });
            _existing.Add(new Product { Id = Guid.NewGuid(), State = ProductState.Matured });

            var stats = (Dictionary<string, int>)(await _service.GetProductStats(new GetProductFilters(), User())).Data;

            Assert.Equal(1, stats["A"]);
            Assert.Equal(2, stats["I"]);   // Inactive + Matured folded together
            Assert.Equal(3, stats["All"]);
        }
    }
}
