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
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for SubPortfolioRequestService.CreateRequest — the sub-portfolio creation
    /// (maker-checker) flow. Real logic runs; the request, sub-portfolio and booking repositories
    /// plus the activity log are mocked.
    ///
    /// Covers model validation, the globally-unique code check (skipped for drafts), the
    /// classification whitelist (FVPL/FVOCI/HTM), the draft vs InReview status, and the non-super
    /// submit-for-review path.
    /// </summary>
    public class SubPortfolioRequestServiceTests
    {
        private readonly Mock<IGenericRepository<SubPortfolioRequest>> _requestRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IPortfolioActivityLogService> _log = new();

        private readonly SubPortfolioRequestService _service;

        private SubPortfolio _existingCode; // for the duplicate-code guard
        private readonly List<SubPortfolioRequest> _savedRequests = new();

        public SubPortfolioRequestServiceTests()
        {
            _service = new SubPortfolioRequestService(_requestRepo.Object, _subPortfolioRepo.Object, _bookingRepo.Object, _log.Object);

            _subPortfolioRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SubPortfolio, bool>>>())).ReturnsAsync(() => _existingCode);
            _requestRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SubPortfolioRequest, bool>>>())).ReturnsAsync((SubPortfolioRequest)null);
            _requestRepo.Setup(r => r.AddAsync(It.IsAny<SubPortfolioRequest>()))
                .Callback<SubPortfolioRequest>(r2 => _savedRequests.Add(r2)).ReturnsAsync((SubPortfolioRequest r2) => r2);
            _requestRepo.Setup(r => r.UpdateAsync(It.IsAny<SubPortfolioRequest>()))
                .Callback<SubPortfolioRequest>(r2 => _savedRequests.Add(r2)).Returns(Task.CompletedTask);
            _log.Setup(l => l.AddLog(It.IsAny<NewPortFolioCategoryLogModel>())).Returns(Task.CompletedTask);
        }

        private static CreateSubPortfolioModel Model(
            Portfolio_Type_Category cat = Portfolio_Type_Category.FVPL,
            bool draft = false, string name = "Growth Book", string code = "SPF-001")
            => new CreateSubPortfolioModel
            {
                SubPortfolioName = name,
                SubPortfolioCode = code,
                PortfolioCategory = cat,
                SubPortfolioCurrency = "NGN",
                SaveAsDraft = draft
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

        [Fact]
        public async Task CreateRequest_MissingRequiredName_Throws()
        {
            var m = Model();
            m.SubPortfolioName = null; // [Required]
            await Assert.ThrowsAsync<ValidationException>(() => _service.CreateRequest(m, User(), "token"));
        }

        [Fact]
        public async Task CreateRequest_DuplicateCode_NonDraft_Throws()
        {
            _existingCode = new SubPortfolio { Id = Guid.NewGuid(), SubPortfolioCode = "SPF-001" };
            var ex = await Assert.ThrowsAsync<ValidationException>(() => _service.CreateRequest(Model(), User(), "token"));
            Assert.Contains("already exists", ex.Message);
        }

        [Fact]
        public async Task CreateRequest_InvalidClassification_Throws()
        {
            var ex = await Assert.ThrowsAsync<ValidationException>(() =>
                _service.CreateRequest(Model(cat: Portfolio_Type_Category.ThirdPartySoloTrade), User(), "token"));
            Assert.Contains("Classification must be FVPL, FVOCI, or HTM", ex.Message);
        }

        [Fact]
        public async Task CreateRequest_Draft_SkipsDuplicateCheck_AndSavesAsDraft()
        {
            _existingCode = new SubPortfolio { Id = Guid.NewGuid(), SubPortfolioCode = "SPF-001" }; // dup exists

            var result = await _service.CreateRequest(Model(draft: true), User(super: false), "token");

            Assert.True(result.Succeeded);
            var request = Assert.Single(_savedRequests.Distinct());
            Assert.Equal(RequestStatus.Draft, request.RequestStatus);
        }

        [Fact]
        public async Task CreateRequest_NonSuper_NonDraft_SubmitsForReview()
        {
            _existingCode = null;

            await _service.CreateRequest(Model(), User(super: false), "token");

            Assert.Contains(_savedRequests, r => r.RequestStatus == RequestStatus.InReview);
            _log.Verify(l => l.AddLog(It.IsAny<NewPortFolioCategoryLogModel>()), Times.Once);
        }

        [Theory]
        [InlineData(Portfolio_Type_Category.FVPL)]
        [InlineData(Portfolio_Type_Category.FVOCI)]
        [InlineData(Portfolio_Type_Category.Amortized_Cost)]
        public async Task CreateRequest_AcceptedClassifications_Proceed(Portfolio_Type_Category cat)
        {
            _existingCode = null;
            var result = await _service.CreateRequest(Model(cat: cat), User(super: false), "token");
            Assert.True(result.Succeeded);
        }
    }
}
