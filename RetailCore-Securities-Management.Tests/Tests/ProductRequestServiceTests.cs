using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for ProductRequestService — the maker-checker approve/reject flow for product
    /// creation, modification, deactivation and reactivation requests. Prior to this file, no test
    /// anywhere exercised ApproveRequest/RejectRequest for products (only ProductService's own
    /// auto-approve-when-super path was covered).
    /// </summary>
    public class ProductRequestServiceTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        private readonly Mock<IGenericRepository<ProductRequest>> _repoRequest = new();
        private readonly Mock<IGenericRepository<Product>> _repoProduct = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmInstrumentRepo = new();
        private readonly Mock<IProductActivityLog> _log = new();

        private readonly ProductRequestService _service;

        private ProductRequest _requestById;
        private Product _productById;
        private readonly List<Product> _addedProducts = new();
        private readonly List<Product> _updatedProducts = new();

        public ProductRequestServiceTests()
        {
            _service = new ProductRequestService(_repoRequest.Object, _repoProduct.Object, _mtmInstrumentRepo.Object, _log.Object);

            _repoRequest.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _requestById);
            _repoRequest.Setup(r => r.UpdateAsync(It.IsAny<ProductRequest>())).Returns(Task.CompletedTask);

            _repoProduct.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _productById);
            _repoProduct.Setup(r => r.AddAsync(It.IsAny<Product>()))
                .Callback<Product>(p => _addedProducts.Add(p)).ReturnsAsync((Product p) => p);
            _repoProduct.Setup(r => r.UpdateAsync(It.IsAny<Product>()))
                .Callback<Product>(p => _updatedProducts.Add(p)).Returns(Task.CompletedTask);
            _repoProduct.Setup(r => r.ExecuteSqlCommandAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            _repoProduct.Setup(r => r.ExecuteScalarAsync<long>(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>())).ReturnsAsync(1L);

            _log.Setup(l => l.AddLog(It.IsAny<NewProductActivityLogModel>())).Returns(Task.CompletedTask);
        }

        private static NewProductModel Model(string name = "FGN Bond 2030")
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
                IsDraft = false
            };

        private static AppUser User(bool super = false)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Name, "Checker"),
                new Claim("branch", "BR01"),
                new Claim("branch_name", "Main"),
                new Claim("is_super", super ? "true" : "false"),
            };
            return new AppUser(new ClaimsPrincipal(new ClaimsIdentity(claims)));
        }

        // MetaInfo defaults to a serialized product model so ApproveRequest (which deserializes it
        // for Create/Modify) has something valid even when the caller doesn't care about its content.
        private static ProductRequest SeedRequest(RequestType type, RequestStatus status, Guid? productId = null, NewProductModel model = null)
            => new()
            {
                Id = Guid.NewGuid(),
                RequestType = type,
                RequestStatus = status,
                ProductId = productId,
                MetaInfo = JsonSerializer.Serialize(model ?? Model(), JsonOptions),
                Created_By = "Maker",
                Created_By_Id = Guid.NewGuid().ToString(),
            };

        // ── Approve ──────────────────────────────────────────────────────────────────

        [Fact]
        public async Task ApproveRequest_NotFound_Throws()
            => await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(Guid.NewGuid(), User()));

        [Fact]
        public async Task ApproveRequest_Draft_Throws()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.Draft);
            await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
        }

        [Fact]
        public async Task ApproveRequest_AlreadyApproved_Throws()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.Approved);
            await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
        }

        [Fact]
        public async Task ApproveRequest_AlreadyRejected_Throws()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.InIssue);
            await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
        }

        [Fact]
        public async Task ApproveRequest_Create_CreatesActiveProductWithGeneratedIdentifiersAndApprovesRequest()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.InReview, model: Model());

            var result = await _service.ApproveRequest(_requestById.Id, User(super: true));

            Assert.True(result.Succeeded);
            var product = Assert.Single(_addedProducts);
            Assert.Equal(ProductState.Active, product.State);
            Assert.Equal("FGN Bond 2030", product.ProductName);
            Assert.False(string.IsNullOrWhiteSpace(product.SecurityName));
            Assert.False(string.IsNullOrWhiteSpace(product.SecurityCode));
            Assert.Equal(_requestById.Id, product.ProductRequestId);
            Assert.Equal(RequestStatus.Approved, _requestById.RequestStatus);
            Assert.Equal(product.Id, _requestById.ProductId);
        }

        [Fact]
        public async Task ApproveRequest_Modify_UpdatesExistingProductAndApprovesRequest()
        {
            var productId = Guid.NewGuid();
            _productById = new Product { Id = productId, ProductName = "Old Name", SecurityName = "SEC", SecurityCode = "CODE" };
            _requestById = SeedRequest(RequestType.Modify, RequestStatus.InReview, productId, Model(name: "New Name"));

            var result = await _service.ApproveRequest(_requestById.Id, User(super: true));

            Assert.True(result.Succeeded);
            var updated = Assert.Single(_updatedProducts);
            Assert.Equal("New Name", updated.ProductName);
            Assert.Equal(RequestStatus.Approved, _requestById.RequestStatus);
            Assert.Empty(_addedProducts); // modification never creates a new product
        }

        [Fact]
        public async Task ApproveRequest_Modify_ProductNotFound_Throws()
        {
            _productById = null;
            _requestById = SeedRequest(RequestType.Modify, RequestStatus.InReview, Guid.NewGuid());

            await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User(super: true)));
        }

        [Fact]
        public async Task ApproveRequest_Deactivation_SetsProductInactiveAndApprovesRequest()
        {
            var product = new Product { Id = Guid.NewGuid(), ProductName = "P", State = ProductState.Active };
            _productById = product;
            _requestById = SeedRequest(RequestType.Deactivation, RequestStatus.InReview, product.Id,
                model: null);
            _requestById.MetaInfo = JsonSerializer.Serialize(new DeactivationRequestModel { ProductId = product.Id }, JsonOptions);

            var result = await _service.ApproveRequest(_requestById.Id, User(super: true));

            Assert.True(result.Succeeded);
            Assert.Equal(ProductState.Inactive, product.State);
            Assert.Contains(_updatedProducts, p => p.Id == product.Id);
        }

        [Fact]
        public async Task ApproveRequest_Reactivation_SetsProductActiveAndApprovesRequest()
        {
            var product = new Product { Id = Guid.NewGuid(), ProductName = "P", State = ProductState.Inactive };
            _productById = product;
            _requestById = SeedRequest(RequestType.Reactivation, RequestStatus.InReview, product.Id);

            var result = await _service.ApproveRequest(_requestById.Id, User(super: true));

            Assert.True(result.Succeeded);
            Assert.Equal(ProductState.Active, product.State);
            Assert.Contains(_updatedProducts, p => p.Id == product.Id);
        }

        // ── Reject ───────────────────────────────────────────────────────────────────

        [Fact]
        public async Task RejectRequest_NotFound_Throws()
            => await Assert.ThrowsAsync<ValidationException>(() =>
                _service.RejectRequest(Guid.NewGuid(), User(), new RejectRequestModel("bad")));

        [Fact]
        public async Task RejectRequest_Draft_Throws()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.Draft);
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.RejectRequest(_requestById.Id, User(), new RejectRequestModel("bad")));
        }

        [Fact]
        public async Task RejectRequest_AlreadyApproved_Throws()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.Approved);
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.RejectRequest(_requestById.Id, User(), new RejectRequestModel("bad")));
        }

        [Fact]
        public async Task RejectRequest_AlreadyRejected_Throws()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.InIssue);
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.RejectRequest(_requestById.Id, User(), new RejectRequestModel("bad")));
        }

        [Fact]
        public async Task RejectRequest_Create_SetsInIssueWithReasonAndComment()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.InReview);
            var user = User();

            var result = await _service.RejectRequest(_requestById.Id, user, new RejectRequestModel("Duplicate instrument"));

            Assert.True(result.Succeeded);
            Assert.Equal(RequestStatus.InIssue, _requestById.RequestStatus);
            Assert.Equal("Duplicate instrument", _requestById.Reason);
            Assert.Equal(user.UserId, _requestById.Approved_By_Id);
            Assert.Contains("creation rejected", _requestById.LastComment, StringComparison.OrdinalIgnoreCase);
            _repoRequest.Verify(r => r.UpdateAsync(_requestById), Times.Once);
        }

        [Fact]
        public async Task RejectRequest_Modify_SetsInIssueWithModificationComment()
        {
            var productId = Guid.NewGuid();
            _productById = new Product { Id = productId, ProductName = "P" };
            _requestById = SeedRequest(RequestType.Modify, RequestStatus.InReview, productId);

            await _service.RejectRequest(_requestById.Id, User(), new RejectRequestModel("Needs more detail"));

            Assert.Equal(RequestStatus.InIssue, _requestById.RequestStatus);
            Assert.Contains("modification rejected", _requestById.LastComment, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task RejectRequest_WithRouteTo_UpdatesInitiator()
        {
            _requestById = SeedRequest(RequestType.Create, RequestStatus.InReview);
            var routeTo = new BasicUserInfo { UserId = Guid.NewGuid(), FullName = "Second Maker" };

            await _service.RejectRequest(_requestById.Id, User(), new RejectRequestModel("Needs fixing") { RouteTo = routeTo });

            Assert.Equal(routeTo.UserId, _requestById.InitiatorId);
            Assert.Equal("Second Maker", _requestById.InitiatorName);
        }
    }
}
