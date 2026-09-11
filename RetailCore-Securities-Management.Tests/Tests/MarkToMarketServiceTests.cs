using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for MarkToMarketService's draft/submit request lifecycle — specifically that
    /// resubmitting a batch without its MarkToMarketRequestId (but with the BatchId echoed back
    /// from an earlier draft save) reuses the existing Draft row instead of leaving it stranded
    /// as a duplicate alongside the new one.
    /// </summary>
    public class MarkToMarketServiceTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketRequest>> _requestRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<MarketDataSnapshot>> _snapshotRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _portfolioCategoryRepo = new();
        private readonly Mock<ISecurityActivityLogService> _activityLogService = new();
        private readonly Mock<IBondCalculationService> _bondCalc = new();
        private readonly Mock<IDiscountCalculatorService> _discountCalc = new();
        private readonly Mock<IJournalPostService> _journalPostService = new();

        private readonly MarkToMarketService _service;
        private readonly List<MarkToMarketRequest> _requests = new();

        public MarkToMarketServiceTests()
        {
            _service = new MarkToMarketService(
                _bookingRepo.Object, _mtmRepo.Object, _requestRepo.Object, _productRepo.Object,
                _snapshotRepo.Object, _portfolioCategoryRepo.Object, _activityLogService.Object,
                _bondCalc.Object, _discountCalc.Object, _journalPostService.Object,
                Mock.Of<ILogger<MarkToMarketService>>());

            _productRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<Product, bool>>>())).ReturnsAsync((Product)null);

            _requestRepo.Setup(r => r.AddAsync(It.IsAny<MarkToMarketRequest>()))
                .ReturnsAsync((MarkToMarketRequest r) =>
                {
                    r.Id = Guid.NewGuid();
                    _requests.Add(r);
                    return r;
                });
            _requestRepo.Setup(r => r.UpdateAsync(It.IsAny<MarkToMarketRequest>())).Returns(Task.CompletedTask);
            _requestRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync((Guid id) => _requests.FirstOrDefault(x => x.Id == id));
            _requestRepo.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<MarkToMarketRequest, bool>>>(),
                    It.IsAny<Func<IQueryable<MarkToMarketRequest>, IOrderedQueryable<MarkToMarketRequest>>>(),
                    It.IsAny<Expression<Func<MarkToMarketRequest, object>>[]>()))
                .ReturnsAsync((Expression<Func<MarkToMarketRequest, bool>> filter,
                        Func<IQueryable<MarkToMarketRequest>, IOrderedQueryable<MarkToMarketRequest>> orderBy,
                        Expression<Func<MarkToMarketRequest, object>>[] includes) =>
                    _requests.AsQueryable().Where(filter));

            _activityLogService.Setup(s => s.AddLog(It.IsAny<NewSecurityBookingLogModel>())).Returns(Task.CompletedTask);
        }

        private static AppUser User(bool super = false) => new AppUser(new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Name, "Maker User"),
            new Claim("is_super", super ? "true" : "false")
        })));

        private static MarkToMarketSecuritiesModel DraftModel(Guid? requestId, Guid? batchId) => new()
        {
            MarkToMarketRequestId = requestId,
            BatchId = batchId,
            IsDraft = true,
            ProductType = ProductType.InterestBearing,
            markToMarketModel = new List<MarkToMarketModel>
            {
                new()
                {
                    InstrumentName = "FGN 12% 2028",
                    NewPrice = 50m,
                    RevaluationDate = DateOnly.FromDateTime(DateTime.UtcNow)
                }
            }
        };

        private static MarkToMarketSecuritiesModel SubmitModel(Guid? requestId, decimal newPrice = 55m) => new()
        {
            MarkToMarketRequestId = requestId,
            IsDraft = false,
            ProductType = ProductType.InterestBearing,
            markToMarketModel = new List<MarkToMarketModel>
            {
                new()
                {
                    InstrumentName = "FGN 12% 2028",
                    NewPrice = newPrice,
                    RevaluationDate = DateOnly.FromDateTime(DateTime.UtcNow)
                }
            }
        };

        // Seeds an existing request directly into the backing store, as if it had already gone
        // through a prior draft/submit/reject cycle, without exercising the service under test.
        private MarkToMarketRequest SeedExistingRequest(RequestStatus status)
        {
            var request = new MarkToMarketRequest { Id = Guid.NewGuid(), RequestStatus = status, BatchId = Guid.NewGuid() };
            _requests.Add(request);
            return request;
        }

        [Fact]
        public async Task ResubmitWithEarlierBatchId_ReusesExistingDraft_DoesNotDuplicate()
        {
            var user = User();

            var first = await _service.UpdatePriceMTM(DraftModel(requestId: null, batchId: null), user);
            var savedBatchId = _requests.Single().BatchId;

            // Simulate a client that carries the BatchId forward from the draft save but not the
            // MarkToMarketRequestId — this used to insert a second, stranded Draft row.
            var second = await _service.UpdatePriceMTM(DraftModel(requestId: null, batchId: savedBatchId), user);

            Assert.Single(_requests);
            Assert.Equal(first.Data, second.Data);
            _requestRepo.Verify(r => r.AddAsync(It.IsAny<MarkToMarketRequest>()), Times.Once);
            _requestRepo.Verify(r => r.UpdateAsync(It.IsAny<MarkToMarketRequest>()), Times.Once);
        }

        [Fact]
        public async Task UnrelatedDraftSaves_WithNoBatchId_CreateSeparateRequests()
        {
            var user = User();

            await _service.UpdatePriceMTM(DraftModel(requestId: null, batchId: null), user);
            await _service.UpdatePriceMTM(DraftModel(requestId: null, batchId: null), user);

            Assert.Equal(2, _requests.Count);
            Assert.NotEqual(_requests[0].BatchId, _requests[1].BatchId);
            _requestRepo.Verify(r => r.AddAsync(It.IsAny<MarkToMarketRequest>()), Times.Exactly(2));
        }

        // ── Modifying an existing request by status ─────────────────────────────────

        [Fact]
        public async Task ModifyRequest_InReview_Succeeds()
        {
            var existing = SeedExistingRequest(RequestStatus.InReview);

            var result = await _service.UpdatePriceMTM(SubmitModel(existing.Id), User());

            Assert.Equal(existing.Id, result.Data);
            Assert.Single(_requests); // updated in place, not duplicated
            Assert.Equal(RequestStatus.InReview, existing.RequestStatus); // resubmitted, back to InReview
            _requestRepo.Verify(r => r.UpdateAsync(It.IsAny<MarkToMarketRequest>()), Times.Once);
            _requestRepo.Verify(r => r.AddAsync(It.IsAny<MarkToMarketRequest>()), Times.Never);
        }

        [Fact]
        public async Task ModifyRequest_Rejected_Succeeds()
        {
            var existing = SeedExistingRequest(RequestStatus.InIssue);

            var result = await _service.UpdatePriceMTM(SubmitModel(existing.Id), User());

            Assert.Equal(existing.Id, result.Data);
            Assert.Single(_requests);
            Assert.Equal(RequestStatus.InReview, existing.RequestStatus); // resubmitted out of Rejected
            _requestRepo.Verify(r => r.UpdateAsync(It.IsAny<MarkToMarketRequest>()), Times.Once);
            _requestRepo.Verify(r => r.AddAsync(It.IsAny<MarkToMarketRequest>()), Times.Never);
        }

        [Fact]
        public async Task ModifyRequest_Draft_Succeeds()
        {
            var existing = SeedExistingRequest(RequestStatus.Draft);

            var result = await _service.UpdatePriceMTM(DraftModel(existing.Id, existing.BatchId), User());

            Assert.Equal(existing.Id, result.Data);
            Assert.Single(_requests);
            _requestRepo.Verify(r => r.UpdateAsync(It.IsAny<MarkToMarketRequest>()), Times.Once);
            _requestRepo.Verify(r => r.AddAsync(It.IsAny<MarkToMarketRequest>()), Times.Never);
        }

        [Fact]
        public async Task ModifyRequest_Approved_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.Approved);

            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.UpdatePriceMTM(SubmitModel(existing.Id), User()));

            _requestRepo.Verify(r => r.UpdateAsync(It.IsAny<MarkToMarketRequest>()), Times.Never);
        }
    }
}
