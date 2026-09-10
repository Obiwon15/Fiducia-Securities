using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Threading.Tasks;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for PortfolioCategoryService — the treasury (account) GL-mapping maker-checker
    /// create/edit flow. The real logic runs; the mapping + request repositories and the activity log
    /// are mocked.
    ///
    /// Covers the VerifyName uniqueness guard (per (Category, Sub_Category), with the third-party
    /// "Ledger" wording and the edit self-exclusion), the draft path, the non-super InReview path,
    /// the super auto-approve path (mapping created Active + request Approved), and the edit-not-found guard.
    /// </summary>
    public class PortfolioCategoryServiceTests
    {
        private readonly Mock<IGenericRepository<PortfolioCategory>> _repo = new();
        private readonly Mock<IGenericRepository<PortfolioCategoryRequest>> _repoRequest = new();
        private readonly Mock<IPortfolioActivityLogService> _log = new();

        private readonly PortfolioCategoryService _service;

        private readonly List<PortfolioCategory> _existing = new();     // for VerifyName
        private PortfolioCategory _categoryById;                        // for Edit lookup
        private PortfolioCategoryRequest _requestById;                  // for Edit-by-request lookup

        private readonly List<PortfolioCategory> _addedCategories = new();
        private readonly List<PortfolioCategory> _updatedCategories = new();
        private readonly List<PortfolioCategoryRequest> _savedRequests = new();
        private readonly List<NewPortFolioCategoryLogModel> _logs = new();

        public PortfolioCategoryServiceTests()
        {
            _service = new PortfolioCategoryService(_repo.Object, _repoRequest.Object, _log.Object);

            _repo.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<PortfolioCategory, bool>>>(),
                    It.IsAny<Func<IQueryable<PortfolioCategory>, IOrderedQueryable<PortfolioCategory>>>(),
                    It.IsAny<Expression<Func<PortfolioCategory, object>>[]>()))
                .ReturnsAsync(() => _existing.AsQueryable());
            _repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _categoryById);
            _repoRequest.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _requestById);

            _repo.Setup(r => r.AddAsync(It.IsAny<PortfolioCategory>()))
                .Callback<PortfolioCategory>(c => _addedCategories.Add(c)).ReturnsAsync((PortfolioCategory c) => c);
            _repo.Setup(r => r.UpdateAsync(It.IsAny<PortfolioCategory>()))
                .Callback<PortfolioCategory>(c => _updatedCategories.Add(c)).Returns(Task.CompletedTask);
            _repoRequest.Setup(r => r.AddAsync(It.IsAny<PortfolioCategoryRequest>()))
                .Callback<PortfolioCategoryRequest>(r2 => _savedRequests.Add(r2)).ReturnsAsync((PortfolioCategoryRequest r2) => r2);
            _repoRequest.Setup(r => r.UpdateAsync(It.IsAny<PortfolioCategoryRequest>()))
                .Callback<PortfolioCategoryRequest>(r2 => _savedRequests.Add(r2)).Returns(Task.CompletedTask);
            _log.Setup(l => l.AddLog(It.IsAny<NewPortFolioCategoryLogModel>()))
                .Callback<NewPortFolioCategoryLogModel>(l2 => _logs.Add(l2)).Returns(Task.CompletedTask);
        }

        private static NewPortfolioCategoryModel Model(
            Portfolio_Type_Category cat = Portfolio_Type_Category.FVPL,
            Security_Category sub = Security_Category.FGN_Bonds,
            bool draft = false)
            => new NewPortfolioCategoryModel
            {
                Category = cat,
                Sub_Category = sub,
                IsDraft = draft,
                FaceValueAccount = "1001",
                CBN_NostroAccount = "1005"
            };

        private static AppUser User(bool super = false)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), // RequestMapping does Guid.Parse
                new Claim(ClaimTypes.Name, "Maker"),
                new Claim("branch", "BR01"),
                new Claim("branch_name", "Main"),
                new Claim("is_super", super ? "true" : "false"),
            };
            return new AppUser(new ClaimsPrincipal(new ClaimsIdentity(claims)));
        }

        // ── VerifyName ────────────────────────────────────────────────────────────

        [Fact]
        public async Task VerifyName_NoDuplicate_ReturnsAvailable()
        {
            var result = await _service.VerifyName(new VerifyPortfolioCategoryModel
            { Category = Portfolio_Type_Category.FVPL, Sub_Category = Security_Category.FGN_Bonds });

            Assert.True(result.Succeeded);
        }

        [Fact]
        public async Task VerifyName_Duplicate_ThrowsSubCategoryMessage()
        {
            _existing.Add(new PortfolioCategory { Id = Guid.NewGuid() });
            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.VerifyName(
                new VerifyPortfolioCategoryModel { Category = Portfolio_Type_Category.FVPL, Sub_Category = Security_Category.FGN_Bonds }));
            Assert.Contains("sub category already exists", ex.Message);
        }

        [Fact]
        public async Task VerifyName_DuplicateThirdParty_ThrowsLedgerMessage()
        {
            _existing.Add(new PortfolioCategory { Id = Guid.NewGuid() });
            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.VerifyName(
                new VerifyPortfolioCategoryModel { Category = Portfolio_Type_Category.ThirdPartySoloTrade, Sub_Category = Security_Category.FGN_Bonds }));
            Assert.Contains("Ledger already exists", ex.Message);
        }

        [Fact]
        public async Task VerifyName_ExcludesSelfById_OnEdit()
        {
            var selfId = Guid.NewGuid();
            _existing.Add(new PortfolioCategory { Id = selfId }); // only match is the record being edited

            var result = await _service.VerifyName(new VerifyPortfolioCategoryModel
            { Category = Portfolio_Type_Category.FVPL, Sub_Category = Security_Category.FGN_Bonds, Id = selfId });

            Assert.True(result.Succeeded);
        }

        // ── Add ─────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task Add_NonSuper_NonDraft_SubmitsRequestForReview_WithoutCreatingMapping()
        {
            await _service.Add(Model(), User(super: false));

            Assert.Empty(_addedCategories); // no GL mapping created until approved
            var request = Assert.Single(_savedRequests.Distinct());
            Assert.Equal(RequestStatus.InReview, request.RequestStatus);
            var log = Assert.Single(_logs);
            Assert.Null(log.PortfolioCategoryId); // nothing created yet
        }

        [Fact]
        public async Task Add_Super_NonDraft_CreatesActiveMapping_AndApprovesRequest()
        {
            await _service.Add(Model(), User(super: true));

            var category = Assert.Single(_addedCategories);
            Assert.Equal(ProductState.Active, category.State);
            Assert.Equal(Portfolio_Type_Category.FVPL, category.Category);
            Assert.Equal(Security_Category.FGN_Bonds, category.Sub_Category);
            Assert.Equal("1001", category.FaceValueAccount);

            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.Approved);
            Assert.Contains(_logs, l => l.PortfolioCategoryId == category.Id);
        }

        [Fact]
        public async Task Add_Draft_SavesDraftRequest_WithoutVerifyingNameOrCreatingMapping()
        {
            // A duplicate exists, but drafts skip VerifyName — so no throw and no mapping created.
            _existing.Add(new PortfolioCategory { Id = Guid.NewGuid() });

            await _service.Add(Model(draft: true), User(super: false));

            Assert.Empty(_addedCategories);
            Assert.Single(_savedRequests.Distinct());
        }

        [Fact]
        public async Task Add_NonDraft_DuplicateMapping_Throws()
        {
            _existing.Add(new PortfolioCategory { Id = Guid.NewGuid() });
            await Assert.ThrowsAsync<ValidationException>(() => _service.Add(Model(), User(super: false)));
        }

        // ── Edit ─────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task Edit_ExistingMapping_NonSuper_SubmitsUpdateForReview()
        {
            var id = Guid.NewGuid();
            _categoryById = new PortfolioCategory { Id = id, Category = Portfolio_Type_Category.FVPL, Sub_Category = Security_Category.FGN_Bonds };

            await _service.Edit(id, Model(), User(super: false));

            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.InReview);
            Assert.Empty(_updatedCategories); // not applied until approved
        }

        [Fact]
        public async Task Edit_ExistingMapping_Super_AppliesUpdateActive()
        {
            var id = Guid.NewGuid();
            _categoryById = new PortfolioCategory { Id = id, Category = Portfolio_Type_Category.FVPL, Sub_Category = Security_Category.FGN_Bonds };

            await _service.Edit(id, Model(), User(super: true));

            var updated = Assert.Single(_updatedCategories);
            Assert.Equal(ProductState.Active, updated.State);
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.Approved);
        }

        [Fact]
        public async Task Edit_NotFound_Throws()
        {
            _categoryById = null;   // no mapping
            _requestById = null;    // no request either
            await Assert.ThrowsAsync<ValidationException>(() => _service.Edit(Guid.NewGuid(), Model(), User(super: false)));
        }
    }
}
