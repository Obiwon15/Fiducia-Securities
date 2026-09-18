using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Threading.Tasks;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for CustomerPortfolioService — customer (portfolio) creation/configuration and
    /// sub-account creation. Real logic runs; the customer, request, sub-account, sub-account-request
    /// and transaction repositories plus the activity log are mocked.
    ///
    /// Covers the create guards (one portfolio per CustomerId, sub-account endpoint routing), the draft
    /// path, sub-account creation (parent existence, duplicate name, auto-approved build) and the
    /// VerifyCustomerName duplicate/self-exclusion behaviour (whose null-check bug this fix corrects).
    /// </summary>
    public class CustomerPortfolioServiceTests
    {
        private readonly Mock<IGenericRepository<CustomerPortfolio>> _customerRepo = new();
        private readonly Mock<IGenericRepository<CustomerPortfolioRequest>> _repoRequest = new();
        private readonly Mock<IGenericRepository<SubAccount>> _repoSubAccount = new();
        private readonly Mock<IGenericRepository<SubAccountRequest>> _repoSubAccountRequest = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _repoTx = new();
        private readonly Mock<IPortfolioActivityLogService> _log = new();

        private readonly CustomerPortfolioService _service;

        private readonly List<CustomerPortfolio> _existing = new(); // for VerifyCustomerName
        private CustomerPortfolio _customerById;                     // for Edit / AddSubAccount parent
        private CustomerPortfolio _existingByCustomerId;            // for SaveRequest duplicate guard
        private CustomerPortfolioRequest _requestById;
        private SubAccount _existingSubAccount;                      // for AddSubAccount duplicate guard
        private SubAccount _subAccountById;                         // for EditSubAccount target lookup
        private SubAccountRequest _subAccountRequestById;           // for EditSubAccount request lookup

        private readonly List<CustomerPortfolio> _addedCustomers = new();
        private readonly List<CustomerPortfolio> _updatedCustomers = new();
        private readonly List<CustomerPortfolioRequest> _savedRequests = new();
        private readonly List<SubAccount> _addedSubAccounts = new();
        private readonly List<SubAccount> _updatedSubAccounts = new();
        private readonly List<SubAccountRequest> _savedSubAccountRequests = new();
        private readonly List<SubAccountRequest> _updatedSubAccountRequests = new();

        public CustomerPortfolioServiceTests()
        {
            _service = new CustomerPortfolioService(_customerRepo.Object, _repoRequest.Object, _repoSubAccount.Object,
                _repoSubAccountRequest.Object, _repoTx.Object, _log.Object);

            _customerRepo.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<CustomerPortfolio, bool>>>(),
                    It.IsAny<Func<IQueryable<CustomerPortfolio>, IOrderedQueryable<CustomerPortfolio>>>(),
                    It.IsAny<Expression<Func<CustomerPortfolio, object>>[]>()))
                .ReturnsAsync(() => _existing.AsQueryable());
            _customerRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _customerById);
            _customerRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<CustomerPortfolio, bool>>>())).ReturnsAsync(() => _existingByCustomerId);
            _repoRequest.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _requestById);
            _repoSubAccount.Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>())).ReturnsAsync(() => _existingSubAccount);
            _repoSubAccount.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _subAccountById);
            _repoSubAccountRequest.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _subAccountRequestById);

            _customerRepo.Setup(r => r.AddAsync(It.IsAny<CustomerPortfolio>()))
                .Callback<CustomerPortfolio>(c => _addedCustomers.Add(c)).ReturnsAsync((CustomerPortfolio c) => c);
            _customerRepo.Setup(r => r.UpdateAsync(It.IsAny<CustomerPortfolio>()))
                .Callback<CustomerPortfolio>(c => _updatedCustomers.Add(c)).Returns(Task.CompletedTask);
            _repoRequest.Setup(r => r.AddAsync(It.IsAny<CustomerPortfolioRequest>()))
                .Callback<CustomerPortfolioRequest>(r2 => _savedRequests.Add(r2)).ReturnsAsync((CustomerPortfolioRequest r2) => r2);
            _repoRequest.Setup(r => r.UpdateAsync(It.IsAny<CustomerPortfolioRequest>()))
                .Callback<CustomerPortfolioRequest>(r2 => _savedRequests.Add(r2)).Returns(Task.CompletedTask);
            _repoSubAccount.Setup(r => r.AddAsync(It.IsAny<SubAccount>()))
                .Callback<SubAccount>(s => _addedSubAccounts.Add(s)).ReturnsAsync((SubAccount s) => s);
            _repoSubAccount.Setup(r => r.UpdateAsync(It.IsAny<SubAccount>()))
                .Callback<SubAccount>(s => _updatedSubAccounts.Add(s)).Returns(Task.CompletedTask);
            _repoSubAccountRequest.Setup(r => r.AddAsync(It.IsAny<SubAccountRequest>()))
                .Callback<SubAccountRequest>(s => _savedSubAccountRequests.Add(s)).ReturnsAsync((SubAccountRequest s) => s);
            _repoSubAccountRequest.Setup(r => r.UpdateAsync(It.IsAny<SubAccountRequest>()))
                .Callback<SubAccountRequest>(s => _updatedSubAccountRequests.Add(s)).Returns(Task.CompletedTask);
            _log.Setup(l => l.AddLog(It.IsAny<NewPortFolioCategoryLogModel>())).Returns(Task.CompletedTask);
        }

        private static CustomerPortfolioModel Model(bool draft = false, bool isSubAccount = false)
            => new CustomerPortfolioModel
            {
                FirstName = "Jane", LastName = "Doe", CustomerId = "CUST-1",
                IsDraft = draft, IsSubAccount = isSubAccount
            };

        private static AddSubAccountModel SubModel(Guid parentId)
            => new AddSubAccountModel { CustomerPortfolioId = parentId, Name = "Growth", Description = "d", Currency = "NGN", Amount = 1000m, AccountNumber = "0025876985" };

        private static AppUser User(bool super = false)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), // mappers do Guid.Parse
                new Claim(ClaimTypes.Name, "Maker"),
                new Claim("branch", "BR01"),
                new Claim("branch_name", "Main"),
                new Claim("branch_code", "B1"),
                new Claim("is_super", super ? "true" : "false"),
            };
            return new AppUser(new ClaimsPrincipal(new ClaimsIdentity(claims)));
        }

        // ── Customer portfolio creation ──────────────────────────────────────────────

        [Fact]
        public async Task AddCustomerPortfolio_NonDraft_NewCustomer_SubmitsForReview()
        {
            _existingByCustomerId = null;

            await _service.AddCustomerPortfolio(Model(), User(super: false));

            Assert.Empty(_addedCustomers); // a non-super maker's create goes through review — no portfolio yet
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.InReview);
        }

        [Fact]
        public async Task AddCustomerPortfolio_NonDraft_Super_CreatesAndAutoApproves()
        {
            _existingByCustomerId = null;

            await _service.AddCustomerPortfolio(Model(), User(super: true));

            // Super admin bypasses the checker: the portfolio is created and the request is Approved in one step.
            var created = Assert.Single(_addedCustomers);
            Assert.False(string.IsNullOrWhiteSpace(created.PortfolioCode));   // GeneratePortfolioCode ran
            Assert.False(string.IsNullOrWhiteSpace(created.Approved_By));      // approver stamped
            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.Approved && r.CustomerPortfolioId == created.Id);
        }

        [Fact]
        public async Task AddCustomerPortfolio_CustomerAlreadyHasPortfolio_Throws()
        {
            _existingByCustomerId = new CustomerPortfolio { Id = Guid.NewGuid(), CustomerId = "CUST-1" };
            await Assert.ThrowsAsync<ValidationException>(() => _service.AddCustomerPortfolio(Model(), User(super: false)));
        }

        [Fact]
        public async Task AddCustomerPortfolio_IsSubAccount_NonDraft_RoutesToSubAccountEndpoint()
        {
            var ex = await Assert.ThrowsAsync<ValidationException>(() =>
                _service.AddCustomerPortfolio(Model(isSubAccount: true), User(super: false)));
            Assert.Contains("sub-account endpoint", ex.Message);
        }

        [Fact]
        public async Task AddCustomerPortfolio_Draft_SavesDraftRequest()
        {
            await _service.AddCustomerPortfolio(Model(draft: true), User(super: false));

            Assert.Empty(_addedCustomers);
            Assert.Single(_savedRequests.Distinct());
        }

        // ── Sub-account creation ─────────────────────────────────────────────────────

        [Fact]
        public async Task AddSubAccount_ParentPortfolioNotFound_Throws()
        {
            _customerById = null;
            await Assert.ThrowsAsync<ValidationException>(() => _service.AddSubAccount(SubModel(Guid.NewGuid()), User()));
        }

        [Fact]
        public async Task AddSubAccount_DuplicateName_Throws()
        {
            var parentId = Guid.NewGuid();
            _customerById = new CustomerPortfolio { Id = parentId };
            _existingSubAccount = new SubAccount { Id = Guid.NewGuid(), Name = "Growth" };

            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.AddSubAccount(SubModel(parentId), User()));
            Assert.Contains("already exists", ex.Message);
        }

        [Fact]
        public async Task AddSubAccount_Valid_CreatesApprovedSubAccountUnderParent()
        {
            var parentId = Guid.NewGuid();
            _customerById = new CustomerPortfolio { Id = parentId };
            _existingSubAccount = null;

            var result = await _service.AddSubAccount(SubModel(parentId), User());

            var sub = Assert.Single(_addedSubAccounts);
            Assert.Equal(parentId, sub.CustomerPortfolioId);
            Assert.Equal("Growth", sub.Name);
            Assert.Equal(sub.Id, result.Data);

            var req = Assert.Single(_savedSubAccountRequests);
            Assert.Equal(RequestStatus.Approved, req.RequestStatus);
        }
        //[Fact]
        //public async Task AddSubAccount_Valid_SubmitsRequestInReview()
        //{
        //    var parentId = Guid.NewGuid();
        //    _customerById = new CustomerPortfolio { Id = parentId };
        //    _existingSubAccount = null;

        //    var result = await _service.AddSubAccount(SubModel(parentId), User());

        //    // No SubAccount entity is created at submission time — only a SubAccountRequest
        //    Assert.Empty(_addedSubAccounts);

        //    // A single SubAccountRequest is persisted with InReview status
        //    var req = Assert.Single(_savedSubAccountRequests);
        //    Assert.Equal(RequestStatus.InReview, req.RequestStatus);

        //    // The response returns the request Id so the caller can track the pending request
        //    Assert.Equal(req.Id, result.Data);

        //    // AccountNumber captured from the model and stored on the request
        //    Assert.Equal("0025876985", req.AccountNumber);

        //    // Request is linked to the parent portfolio
        //    Assert.Equal(parentId, req.CustomerPortfolioId);
        //}

        // ── Edit + VerifyCustomerName (bug fix) ──────────────────────────────────────
        [Fact]
        public async Task EditCustomerPortfolio_NotFound_Throws()
        {
            _customerById = null;
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.EditCustomerPortfolio(Guid.NewGuid(), Model(), User(super: false)));
        }

        [Fact]
        public async Task EditCustomerPortfolio_NonSuper_SubmitsForReview()
        {
            // Regression guard: this used to always throw because VerifyCustomerName treated the
            // never-null IQueryable as a duplicate. With no other customer of this name, edit proceeds.
            var id = Guid.NewGuid();
            _customerById = new CustomerPortfolio { Id = id, FirstName = "Jane", LastName = "Doe" };
            _existing.Clear(); // no OTHER customer with this name

            await _service.EditCustomerPortfolio(id, Model(), User(super: false));

            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.InReview);
        }

        [Fact]
        public async Task VerifyCustomerName_NoDuplicate_ReturnsAvailable()
        {
            _existing.Clear();
            Assert.True((await _service.VerifyCustomerName(
                new VerifyCustomerPortfolioModel { FirstName = "New", LastName = "Person" })).Succeeded);
        }

        [Fact]
        public async Task VerifyCustomerName_Duplicate_Throws()
        {
            _existing.Add(new CustomerPortfolio { Id = Guid.NewGuid(), FirstName = "Jane", LastName = "Doe" });
            await Assert.ThrowsAsync<ValidationException>(() => _service.VerifyCustomerName(
                new VerifyCustomerPortfolioModel { FirstName = "Jane", LastName = "Doe" }));
        }

        [Fact]
        public async Task VerifyCustomerName_ExcludesSelfById()
        {
            var selfId = Guid.NewGuid();
            _existing.Add(new CustomerPortfolio { Id = selfId, FirstName = "Jane", LastName = "Doe" });
            Assert.True((await _service.VerifyCustomerName(
                new VerifyCustomerPortfolioModel { FirstName = "Jane", LastName = "Doe", Id = selfId })).Succeeded);
        }

        // ── EditSubAccount — unit tests ───────────────────────────────────────────────

        /// <summary>
        /// Returns the sub-account's id, applies every model field to the entity, stamps
        /// all audit/approval columns from the caller, and persists the update — the
        /// fundamental happy-path contract.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_Valid_UpdatesSubAccountAndReturnsId()
        {
            var subAccountId  = Guid.NewGuid();
            var parentId      = Guid.NewGuid();
            var requestId     = Guid.NewGuid();

            _subAccountById = new SubAccount
            {
                Id          = subAccountId,
                Name        = "OldName",
                Description = "OldDesc",
                Currency    = "USD",
                Amount      = 500m,
                RequestId   = requestId,
                CustomerPortfolioId = parentId
            };
            _customerById = new CustomerPortfolio { Id = parentId };

            // Non-null request so the unconditional request.RequestId log dereference succeeds
            _subAccountRequestById = new SubAccountRequest { Id = Guid.NewGuid(), RequestId = requestId };

            var model = new AddSubAccountModel
            {
                CustomerPortfolioId = parentId,
                Name                = "NewName",
                Description         = "NewDesc",
                Currency            = "NGN",
                Amount              = 2000m,
                AccountNumber       = "0099887766"
            };

            var result = await _service.EditSubAccount(model, subAccountId, User());

            Assert.True(result.Succeeded);
            Assert.Equal(subAccountId, result.Data);

            // Exactly one UpdateAsync call on the SubAccount repo
            var updated = Assert.Single(_updatedSubAccounts);
            Assert.Equal("NewName",    updated.Name);
            Assert.Equal("NewDesc",    updated.Description);
            Assert.Equal("NGN",        updated.Currency);
            Assert.Equal(2000m,        updated.Amount);
            Assert.Equal("0099887766", updated.AccountNumber);
            Assert.Equal(parentId,     updated.CustomerPortfolioId);
        }

        /// <summary>
        /// When the sub-account id does not exist in the repository the service must
        /// throw before touching any other repository.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_SubAccountNotFound_Throws()
        {
            _subAccountById = null; // GetByIdAsync returns null
            _customerById   = new CustomerPortfolio { Id = Guid.NewGuid() };

            var ex = await Assert.ThrowsAsync<ValidationException>(() =>
                _service.EditSubAccount(SubModel(Guid.NewGuid()), Guid.NewGuid(), User()));

            Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(_updatedSubAccounts);
        }

        /// <summary>
        /// When the CustomerPortfolioId in the model does not resolve to an existing
        /// portfolio the service must throw before updating the sub-account.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_ParentPortfolioNotFound_Throws()
        {
            _subAccountById = new SubAccount { Id = Guid.NewGuid(), RequestId = Guid.NewGuid() };
            _customerById   = null; // parent not found

            var ex = await Assert.ThrowsAsync<ValidationException>(() =>
                _service.EditSubAccount(SubModel(Guid.NewGuid()), Guid.NewGuid(), User()));

            Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(_updatedSubAccounts);
        }

        /// <summary>
        /// AccountNumber is mandatory. An empty string must be rejected before any
        /// persistence call is made.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_MissingAccountNumber_Throws()
        {
            var subAccountId = Guid.NewGuid();
            var parentId     = Guid.NewGuid();

            _subAccountById = new SubAccount { Id = subAccountId, RequestId = Guid.NewGuid() };
            _customerById   = new CustomerPortfolio { Id = parentId };

            var model = new AddSubAccountModel
            {
                CustomerPortfolioId = parentId,
                Name                = "ValidName",
                AccountNumber       = ""   // intentionally blank
            };

            var ex = await Assert.ThrowsAsync<ValidationException>(() =>
                _service.EditSubAccount(model, subAccountId, User()));

            Assert.Contains("Account Number", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(_updatedSubAccounts);
        }

        /// <summary>
        /// When a SubAccountRequest exists for the sub-account's RequestId, the method
        /// must call UpdateAsync on the request, stamp it Approved, and still update the sub-account.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_ExistingRequest_UpdatesRequestAsApproved_AndUpdatesSubAccount()
        {
            var subAccountId = Guid.NewGuid();
            var parentId     = Guid.NewGuid();
            var requestId    = Guid.NewGuid();

            _subAccountById = new SubAccount
            {
                Id        = subAccountId,
                RequestId = requestId,
                CustomerPortfolioId = parentId
            };
            _customerById = new CustomerPortfolio { Id = parentId };

            // Existing request — the conditional block runs
            _subAccountRequestById = new SubAccountRequest
            {
                Id            = Guid.NewGuid(),
                RequestId     = requestId,
                RequestStatus = RequestStatus.InReview
            };

            var model = new AddSubAccountModel
            {
                CustomerPortfolioId = parentId,
                Name                = "UpdatedName",
                AccountNumber       = "1122334455"
            };

            var result = await _service.EditSubAccount(model, subAccountId, User());

            Assert.True(result.Succeeded);

            // Request must have been updated with Approved status
            var updatedReq = Assert.Single(_updatedSubAccountRequests);
            Assert.Equal(RequestStatus.Approved, updatedReq.RequestStatus);

            // Sub-account is also updated
            Assert.Single(_updatedSubAccounts);
        }

        /// <summary>
        /// When no SubAccountRequest exists the conditional block is skipped entirely —
        /// no UpdateAsync on the request repo — but the sub-account is still updated.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_NoExistingRequest_SkipsRequestUpdate_StillUpdatesSubAccount()
        {
            var subAccountId = Guid.NewGuid();
            var parentId     = Guid.NewGuid();

            _subAccountById = new SubAccount
            {
                Id        = subAccountId,
                RequestId = Guid.NewGuid(),
                CustomerPortfolioId = parentId
            };
            _customerById          = new CustomerPortfolio { Id = parentId };
            _subAccountRequestById = null; // no prior request — block is skipped

            var model = new AddSubAccountModel
            {
                CustomerPortfolioId = parentId,
                Name                = "BondFund",
                AccountNumber       = "0055443322"
            };

            await _service.EditSubAccount(model, subAccountId, User());

            // The null-request branch means UpdateAsync on the request repo is never called
            Assert.Empty(_updatedSubAccountRequests);

            // Sub-account is still updated
            Assert.Single(_updatedSubAccounts);
        }

        /// <summary>
        /// The activity log must be written exactly once on a successful edit,
        /// referencing the correct portfolio. Requires a non-null request so the
        /// service's unconditional <c>request.RequestId</c> dereference in the
        /// log call does not NRE.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_Valid_LogsActivity()
        {
            var subAccountId = Guid.NewGuid();
            var parentId     = Guid.NewGuid();
            var requestId    = Guid.NewGuid();

            _subAccountById = new SubAccount
            {
                Id        = subAccountId,
                RequestId = requestId,
                CustomerPortfolioId = parentId
            };
            _customerById = new CustomerPortfolio { Id = parentId };

            // Request must be non-null to avoid NRE on request.RequestId in the log call
            _subAccountRequestById = new SubAccountRequest
            {
                Id        = Guid.NewGuid(),
                RequestId = requestId
            };

            var model = new AddSubAccountModel
            {
                CustomerPortfolioId = parentId,
                Name                = "LogTest",
                AccountNumber       = "9988776655"
            };

            await _service.EditSubAccount(model, subAccountId, User());

            _log.Verify(l => l.AddLog(It.Is<NewPortFolioCategoryLogModel>(
                m => m.CustomerPortfolioId == parentId)), Times.Once);
        }

        // ── EditSubAccount — integration tests ────────────────────────────────────────
        // These tests wire the full service method end-to-end with real logic and verify
        // that all three concerns — guard, persistence, and audit — work together across
        // the happy path and the two main repository-state branches.

        /// <summary>
        /// Integration: complete round-trip when the sub-account HAS a prior request record.
        /// The request block runs: request is updated to Approved, the sub-account entity is
        /// updated, and the activity log fires — all with consistent identity data.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_Integration_ExistingRequest_FullRoundTrip()
        {
            var subAccountId = Guid.NewGuid();
            var parentId     = Guid.NewGuid();
            var requestId    = Guid.NewGuid();
            var user         = User();

            _subAccountById = new SubAccount
            {
                Id                  = subAccountId,
                Name                = "Legacy Fund",
                Description         = "Old description",
                Currency            = "USD",
                Amount              = 500_000m,
                AccountNumber       = "1111111111",
                RequestId           = requestId,
                CustomerPortfolioId = parentId
            };
            _customerById = new CustomerPortfolio
            {
                Id          = parentId,
                AccountId   = "ACC-001",
                AccountName = "Grace Okonkwo",
                CustomerId  = "1993512594"
            };
            // Existing request — the conditional block runs
            _subAccountRequestById = new SubAccountRequest
            {
                Id            = Guid.NewGuid(),
                RequestId     = requestId,
                RequestStatus = RequestStatus.InReview
            };

            var model = new AddSubAccountModel
            {
                CustomerPortfolioId = parentId,
                Name                = "Grace O Bond",
                Description         = "Dedicated sub-account for sovereign bond trading",
                Currency            = "NGN",
                Amount              = 10_000_000m,
                AccountNumber       = "0098984382"
            };

            var result = await _service.EditSubAccount(model, subAccountId, user);

            // ── Response ────────────────────────────────────────────────────
            Assert.True(result.Succeeded);
            Assert.Equal(subAccountId, result.Data);
            Assert.Equal("Sub account updated successfully", result.Message);

            // ── Sub-account entity ───────────────────────────────────────────
            var updated = Assert.Single(_updatedSubAccounts);
            Assert.Equal("Grace O Bond",                                        updated.Name);
            Assert.Equal("Dedicated sub-account for sovereign bond trading",    updated.Description);
            Assert.Equal("NGN",         updated.Currency);
            Assert.Equal(10_000_000m,   updated.Amount);
            Assert.Equal("0098984382",  updated.AccountNumber);
            Assert.Equal(parentId,      updated.CustomerPortfolioId);
            Assert.NotNull(updated.Approved_By);
            Assert.NotNull(updated.Approved_By_Id);
            Assert.True(updated.Updated_At <= DateTime.UtcNow);

            // ── Request record updated to Approved ───────────────────────────
            var updatedReq = Assert.Single(_updatedSubAccountRequests);
            Assert.Equal(RequestStatus.Approved, updatedReq.RequestStatus);
            Assert.Equal(updated.Approved_By,    updatedReq.Approved_By);
            Assert.Equal(updated.Approved_By_Id, updatedReq.Approved_By_Id);
            Assert.NotNull(updatedReq.ApprovedOn);

            // ── Activity log ─────────────────────────────────────────────────
            _log.Verify(l => l.AddLog(It.Is<NewPortFolioCategoryLogModel>(
                m => m.CustomerPortfolioId == parentId &&
                     m.Description.Contains("Grace O Bond"))), Times.Once);
        }

        /// <summary>
        /// Integration: guard chain fires in the correct order — sub-account check before
        /// portfolio check. Neither sub-account nor request repos are written.
        /// </summary>
        [Fact]
        public async Task EditSubAccount_Integration_GuardChain_SubAccountMissing_NothingPersisted()
        {
            _subAccountById = null;
            _customerById   = new CustomerPortfolio { Id = Guid.NewGuid() };

            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.EditSubAccount(SubModel(Guid.NewGuid()), Guid.NewGuid(), User()));

            Assert.Empty(_updatedSubAccounts);
            Assert.Empty(_updatedSubAccountRequests);
            _log.Verify(l => l.AddLog(It.IsAny<NewPortFolioCategoryLogModel>()), Times.Never);
        }
    }
}
