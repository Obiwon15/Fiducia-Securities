using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Maker-checker regression tests for CustomerPortfolioRequestService.ApproveRequest — the authorizer
    /// side of customer-portfolio creation and modification. The customer, request, sub-account and
    /// sub-account-request repositories plus the activity log are mocked; the real approval logic runs.
    ///
    /// The headline case (<see cref="ApproveCreation_NewPortfolio_CreatesPortfolioAndApproves"/>) is the
    /// regression for the "customer portfolio cannot be null" bug: ApproveCreation new-ed a
    /// CustomerPortfolio, then OVERWROTE it with the duplicate-check query — which returns null on the
    /// happy path — and mapped onto the null reference, so no portfolio creation could ever be approved.
    /// </summary>
    public class CustomerPortfolioRequestServiceTests
    {
        private readonly Mock<IGenericRepository<CustomerPortfolio>> _customerRepo = new();
        private readonly Mock<IGenericRepository<CustomerPortfolioRequest>> _requestRepo = new();
        private readonly Mock<IGenericRepository<SubAccount>> _subAccountRepo = new();
        private readonly Mock<IGenericRepository<SubAccountRequest>> _subRequestRepo = new();
        private readonly Mock<IPortfolioActivityLogService> _log = new();

        private readonly CustomerPortfolioRequestService _service;

        // Controllable mock returns
        private CustomerPortfolioRequest _requestById;   // ApproveRequest → _requestRepo.GetByIdAsync
        private CustomerPortfolio _customerById;          // sub-account parent / Modify target → _customerRepo.GetByIdAsync
        private CustomerPortfolio _duplicateByAccount;    // create dup-check → _customerRepo.GetBy
        private SubAccount _existingSubAccount;           // sub-account dup-name → _subAccountRepo.GetBy

        // Captured side effects
        private readonly List<CustomerPortfolio> _addedCustomers = new();
        private readonly List<CustomerPortfolio> _updatedCustomers = new();
        private readonly List<SubAccount> _addedSubAccounts = new();
        private readonly List<CustomerPortfolioRequest> _savedRequests = new();

        private static readonly JsonSerializerOptions CamelCase =
            new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        public CustomerPortfolioRequestServiceTests()
        {
            _service = new CustomerPortfolioRequestService(
                _customerRepo.Object, _requestRepo.Object, _subAccountRepo.Object, _subRequestRepo.Object, _log.Object);

            _requestRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _requestById);
            _requestRepo.Setup(r => r.UpdateAsync(It.IsAny<CustomerPortfolioRequest>()))
                .Callback<CustomerPortfolioRequest>(r => _savedRequests.Add(r)).Returns(Task.CompletedTask);

            _customerRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(() => _customerById);
            _customerRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<CustomerPortfolio, bool>>>()))
                .ReturnsAsync(() => _duplicateByAccount);
            _customerRepo.Setup(r => r.Count(It.IsAny<Expression<Func<CustomerPortfolio, bool>>>())).ReturnsAsync(0);
            _customerRepo.Setup(r => r.AddAsync(It.IsAny<CustomerPortfolio>()))
                .Callback<CustomerPortfolio>(c => { if (c.Id == Guid.Empty) c.Id = Guid.NewGuid(); _addedCustomers.Add(c); }) // EF assigns the key on add
                .ReturnsAsync((CustomerPortfolio c) => c);
            _customerRepo.Setup(r => r.UpdateAsync(It.IsAny<CustomerPortfolio>()))
                .Callback<CustomerPortfolio>(c => _updatedCustomers.Add(c)).Returns(Task.CompletedTask);

            _subAccountRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()))
                .ReturnsAsync(() => _existingSubAccount);
            _subAccountRepo.Setup(r => r.AddAsync(It.IsAny<SubAccount>()))
                .Callback<SubAccount>(s => _addedSubAccounts.Add(s)).ReturnsAsync((SubAccount s) => s);

            _log.Setup(l => l.AddLog(It.IsAny<NewPortFolioCategoryLogModel>())).Returns(Task.CompletedTask);
        }

        // ── Helpers ──────────────────────────────────────────────────────────────────

        private static AppUser User()
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Name, "Checker"),
                new Claim("branch", "BR01"),
                new Claim("branch_name", "Main"),
                new Claim("branch_code", "B1"),
                new Claim("is_super", "false"),
            };
            return new AppUser(new ClaimsPrincipal(new ClaimsIdentity(claims)));
        }

        private static CustomerPortfolioModel Model(bool isSubAccount = false, Guid id = default, string subName = "Growth")
            => new CustomerPortfolioModel
            {
                Id = id,
                FirstName = "Jane", LastName = "Doe", OtherName = "Q",
                CustomerId = "CUST-1", CustomerNumber = "CN-1", CustomerBVN = "22200011122",
                AccountName = "Jane Doe", AccountNumber = "0025876985",
                PhoneNumber = "08000000000", KYCStatus = "Verified", Status = "Active",
                IsSubAccount = isSubAccount, SubName = subName, SubDescription = "Growth sub",
                Currency = "NGN", Amount = 1000m,
            };

        private static CustomerPortfolioRequest Request(RequestType type, CustomerPortfolioModel model,
            RequestStatus status = RequestStatus.InReview, Guid? customerPortfolioId = null)
            => new CustomerPortfolioRequest
            {
                Id = Guid.NewGuid(),
                RequestId = Guid.NewGuid(),
                RequestType = type,
                RequestStatus = status,
                MetaInfo = JsonSerializer.Serialize(model, CamelCase),
                CustomerPortfolioId = customerPortfolioId,
                Created_By = "Maker",
                Created_By_Id = Guid.NewGuid().ToString(),
            };

        // ── Create (customer portfolio) ──────────────────────────────────────────────

        [Fact] // REGRESSION: previously threw "customer portfolio cannot be null" for every creation.
        public async Task ApproveCreation_NewPortfolio_CreatesPortfolioAndApproves()
        {
            _duplicateByAccount = null;                       // no existing portfolio for this account/BVN
            var model = Model(isSubAccount: false);
            _requestById = Request(RequestType.Create, model);

            var result = await _service.ApproveRequest(_requestById.Id, User());

            Assert.True(result.Succeeded);
            var created = Assert.Single(_addedCustomers);     // the portfolio is actually created now
            Assert.Equal("0025876985", created.AccountNumber);
            Assert.Equal("Jane Doe", created.AccountName);
            Assert.False(string.IsNullOrWhiteSpace(created.PortfolioCode)); // GeneratePortfolioCode ran
            Assert.Equal(RequestStatus.Approved, _requestById.RequestStatus);
            Assert.Equal(created.Id, _requestById.CustomerPortfolioId);      // request links to the new portfolio
            Assert.NotEqual(Guid.Empty, _requestById.CustomerPortfolioId);
        }

        [Fact]
        public async Task ApproveCreation_DuplicateAccountOrBvn_Throws()
        {
            _duplicateByAccount = new CustomerPortfolio { Id = Guid.NewGuid(), AccountNumber = "0025876985" };
            _requestById = Request(RequestType.Create, Model(isSubAccount: false));

            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
            Assert.Contains("already been approved", ex.Message);
            Assert.Empty(_addedCustomers);
        }

        // ── Create (sub-account) ─────────────────────────────────────────────────────

        [Fact]
        public async Task ApproveCreation_SubAccount_CreatesSubAccountAndApproves()
        {
            var parentId = Guid.NewGuid();
            _customerById = new CustomerPortfolio { Id = parentId };  // parent found by model.Id
            _existingSubAccount = null;                                // no duplicate sub-account name
            _requestById = Request(RequestType.Create, Model(isSubAccount: true, id: parentId, subName: "Growth"));

            var result = await _service.ApproveRequest(_requestById.Id, User());

            Assert.True(result.Succeeded);
            var sub = Assert.Single(_addedSubAccounts);
            Assert.Equal("Growth", sub.Name);
            Assert.Equal(parentId, sub.CustomerPortfolioId);
            Assert.Empty(_addedCustomers);                             // a sub-account, not a portfolio
            Assert.Equal(RequestStatus.Approved, _requestById.RequestStatus);
        }

        [Fact]
        public async Task ApproveCreation_SubAccount_ParentNotFound_Throws()
        {
            _customerById = null;                                      // parent lookup returns null
            _requestById = Request(RequestType.Create, Model(isSubAccount: true, id: Guid.NewGuid()));

            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
            Assert.Contains("not found", ex.Message);
            Assert.Empty(_addedSubAccounts);
        }

        [Fact]
        public async Task ApproveCreation_SubAccount_DuplicateName_Throws()
        {
            var parentId = Guid.NewGuid();
            _customerById = new CustomerPortfolio { Id = parentId };
            _existingSubAccount = new SubAccount { Id = Guid.NewGuid(), Name = "Growth" };
            _requestById = Request(RequestType.Create, Model(isSubAccount: true, id: parentId, subName: "Growth"));

            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
            Assert.Contains("already exists", ex.Message);
            Assert.Empty(_addedSubAccounts);
        }

        // ── Modify ───────────────────────────────────────────────────────────────────

        [Fact]
        public async Task ApproveModification_UpdatesExistingPortfolioAndApproves()
        {
            var portfolioId = Guid.NewGuid();
            _customerById = new CustomerPortfolio { Id = portfolioId, AccountNumber = "OLD" };
            _requestById = Request(RequestType.Modify, Model(isSubAccount: false),
                customerPortfolioId: portfolioId);

            var result = await _service.ApproveRequest(_requestById.Id, User());

            Assert.True(result.Succeeded);
            var updated = Assert.Single(_updatedCustomers);
            Assert.Equal("0025876985", updated.AccountNumber);        // mapped from the request
            Assert.Empty(_addedCustomers);
            Assert.Equal(RequestStatus.Approved, _requestById.RequestStatus);
        }

        [Fact]
        public async Task ApproveModification_NoPortfolioAttached_Throws()
        {
            _requestById = Request(RequestType.Modify, Model(isSubAccount: false), customerPortfolioId: null);

            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
            Assert.Contains("No customer portfolio attached", ex.Message);
        }

        // ── Approval guards ──────────────────────────────────────────────────────────

        [Fact]
        public async Task ApproveRequest_NotFound_Throws()
        {
            _requestById = null;
            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(Guid.NewGuid(), User()));
            Assert.Contains("not found", ex.Message);
        }

        [Fact]
        public async Task ApproveRequest_Draft_Throws()
        {
            _requestById = Request(RequestType.Create, Model(), status: RequestStatus.Draft);
            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
            Assert.Contains("draft", ex.Message);
            Assert.Empty(_addedCustomers);
        }

        [Theory]
        [InlineData(RequestStatus.Approved)]
        [InlineData(RequestStatus.InIssue)]
        public async Task ApproveRequest_AlreadyDecided_Throws(RequestStatus status)
        {
            _requestById = Request(RequestType.Create, Model(), status: status);
            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(_requestById.Id, User()));
            Assert.Contains("already been", ex.Message);
            Assert.Empty(_addedCustomers);
        }
    }
}
