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
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for CustomerTradeGLMappingService — the customer-trade GL-mapping maker-checker
    /// create/edit flow. Real logic runs; the mapping + request repositories and the activity log are mocked.
    ///
    /// Covers the VerifyDuplicate guard (one mapping per SecurityCategory, edit self-exclusion, and the
    /// draft path which also verifies), the non-super InReview path, the super auto-approve path
    /// (mapping created Active + request Approved) and the edit-not-found guard.
    /// </summary>
    public class CustomerTradeGLMappingServiceTests
    {
        private readonly Mock<IGenericRepository<CustomerTradeGLMapping>> _repo = new();
        private readonly Mock<IGenericRepository<CustomerTradeGLMappingRequest>> _repoRequest = new();
        private readonly Mock<ISecurityActivityLogService> _log = new();

        private readonly CustomerTradeGLMappingService _service;

        private readonly List<CustomerTradeGLMapping> _existing = new();
        private CustomerTradeGLMapping _mappingById;
        private CustomerTradeGLMappingRequest _requestById;

        private readonly List<CustomerTradeGLMapping> _addedMappings = new();
        private readonly List<CustomerTradeGLMapping> _updatedMappings = new();
        private readonly List<CustomerTradeGLMappingRequest> _savedRequests = new();

        public CustomerTradeGLMappingServiceTests()
        {
            _service = new CustomerTradeGLMappingService(_repo.Object, _repoRequest.Object, _log.Object);

            _repo.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<CustomerTradeGLMapping, bool>>>(),
                    It.IsAny<Func<IQueryable<CustomerTradeGLMapping>, IOrderedQueryable<CustomerTradeGLMapping>>>(),
                    It.IsAny<Expression<Func<CustomerTradeGLMapping, object>>[]>()))
                .ReturnsAsync(() => _existing.AsQueryable());
            _repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _mappingById);
            _repoRequest.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _requestById);

            _repo.Setup(r => r.AddAsync(It.IsAny<CustomerTradeGLMapping>()))
                .Callback<CustomerTradeGLMapping>(c => _addedMappings.Add(c)).ReturnsAsync((CustomerTradeGLMapping c) => c);
            _repo.Setup(r => r.UpdateAsync(It.IsAny<CustomerTradeGLMapping>()))
                .Callback<CustomerTradeGLMapping>(c => _updatedMappings.Add(c)).Returns(Task.CompletedTask);
            _repoRequest.Setup(r => r.AddAsync(It.IsAny<CustomerTradeGLMappingRequest>()))
                .Callback<CustomerTradeGLMappingRequest>(r2 => _savedRequests.Add(r2)).ReturnsAsync((CustomerTradeGLMappingRequest r2) => r2);
            _repoRequest.Setup(r => r.UpdateAsync(It.IsAny<CustomerTradeGLMappingRequest>()))
                .Callback<CustomerTradeGLMappingRequest>(r2 => _savedRequests.Add(r2)).Returns(Task.CompletedTask);
            _log.Setup(l => l.AddLog(It.IsAny<NewSecurityBookingLogModel>())).Returns(Task.CompletedTask);
        }

        private static NewCustomerTradeGLMappingModel Model(
            Security_Category sub = Security_Category.FGN_Bonds, bool draft = false)
            => new NewCustomerTradeGLMappingModel
            {
                SecurityCategory = sub,
                IsDraft = draft,
                CustomerSecuritiesAssetAccount = "1001",
                CustomerAccruedInterestAccount = "1002",
                CustomerSettlementControlAccount = "1003"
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

        // ── VerifyDuplicate ─────────────────────────────────────────────────────────

        [Fact]
        public async Task VerifyDuplicate_None_ReturnsAvailable()
        {
            var result = await _service.VerifyDuplicate(new VerifyCustomerTradeGLMappingModel { SecurityCategory = Security_Category.FGN_Bonds });
            Assert.True(result.Succeeded);
        }

        [Fact]
        public async Task VerifyDuplicate_Existing_Throws()
        {
            _existing.Add(new CustomerTradeGLMapping { Id = Guid.NewGuid() });
            await Assert.ThrowsAsync<ValidationException>(() => _service.VerifyDuplicate(
                new VerifyCustomerTradeGLMappingModel { SecurityCategory = Security_Category.FGN_Bonds }));
        }

        [Fact]
        public async Task VerifyDuplicate_ExcludesSelfById()
        {
            var selfId = Guid.NewGuid();
            _existing.Add(new CustomerTradeGLMapping { Id = selfId });
            var result = await _service.VerifyDuplicate(new VerifyCustomerTradeGLMappingModel
            { SecurityCategory = Security_Category.FGN_Bonds, Id = selfId });
            Assert.True(result.Succeeded);
        }

        // ── Add ──────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task Add_NonSuper_NonDraft_SubmitsForReview_WithoutCreatingMapping()
        {
            await _service.Add(Model(), User(super: false));

            Assert.Empty(_addedMappings);
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.InReview);
        }

        [Fact]
        public async Task Add_Super_NonDraft_CreatesActiveMapping_AndApprovesRequest()
        {
            await _service.Add(Model(), User(super: true));

            var mapping = Assert.Single(_addedMappings);
            Assert.Equal(ProductState.Active, mapping.State);
            Assert.Equal(Security_Category.FGN_Bonds, mapping.SecurityCategory);
            Assert.Equal("1001", mapping.CustomerSecuritiesAssetAccount);
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.Approved);
        }

        [Fact]
        public async Task Add_Draft_NoDuplicate_SavesDraft()
        {
            await _service.Add(Model(draft: true), User(super: false));

            Assert.Empty(_addedMappings);
            Assert.Single(_savedRequests.Distinct());
        }

        [Fact]
        public async Task Add_Draft_Duplicate_Throws()
        {
            // The customer-trade draft path DOES run VerifyDuplicate (unlike the portfolio one).
            _existing.Add(new CustomerTradeGLMapping { Id = Guid.NewGuid() });
            await Assert.ThrowsAsync<ValidationException>(() => _service.Add(Model(draft: true), User(super: false)));
        }

        [Fact]
        public async Task Add_NonDraft_Duplicate_Throws()
        {
            _existing.Add(new CustomerTradeGLMapping { Id = Guid.NewGuid() });
            await Assert.ThrowsAsync<ValidationException>(() => _service.Add(Model(), User(super: false)));
        }

        // ── Edit ──────────────────────────────────────────────────────────────────────

        [Fact]
        public async Task Edit_ExistingMapping_NonSuper_SubmitsUpdateForReview()
        {
            var id = Guid.NewGuid();
            _mappingById = new CustomerTradeGLMapping { Id = id, SecurityCategory = Security_Category.FGN_Bonds };

            await _service.Edit(id, Model(), User(super: false));

            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.InReview);
            Assert.Empty(_updatedMappings);
        }

        [Fact]
        public async Task Edit_ExistingMapping_Super_AppliesUpdateActive()
        {
            var id = Guid.NewGuid();
            _mappingById = new CustomerTradeGLMapping { Id = id, SecurityCategory = Security_Category.FGN_Bonds };

            await _service.Edit(id, Model(), User(super: true));

            var updated = Assert.Single(_updatedMappings);
            Assert.Equal(ProductState.Active, updated.State);
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.Approved);
        }

        [Fact]
        public async Task Edit_NotFound_Throws()
        {
            _mappingById = null;
            _requestById = null;
            await Assert.ThrowsAsync<ValidationException>(() => _service.Edit(Guid.NewGuid(), Model(), User(super: false)));
        }
    }
}
