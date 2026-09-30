using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Text.Json;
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
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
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
        private readonly List<Product> _products = new();
        private readonly List<SecurityBooking> _bookings = new();
        private readonly List<MarkToMarketInstrument> _mtmInstruments = new();
        private readonly List<MarketDataSnapshot> _snapshots = new();

        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        public MarkToMarketServiceTests()
        {
            _service = new MarkToMarketService(
                _bookingRepo.Object, _mtmRepo.Object, _requestRepo.Object, _productRepo.Object,
                _snapshotRepo.Object, _portfolioCategoryRepo.Object, _activityLogService.Object,
                _bondCalc.Object, _discountCalc.Object, _journalPostService.Object,
                Mock.Of<ILogger<MarkToMarketService>>());

            _productRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync((Expression<Func<Product, bool>> pred) => _products.AsQueryable().Where(pred).FirstOrDefault());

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

            _bookingRepo.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SecurityBooking, bool>>>(),
                    It.IsAny<Func<IQueryable<SecurityBooking>, IOrderedQueryable<SecurityBooking>>>(),
                    It.IsAny<Expression<Func<SecurityBooking, object>>[]>()))
                .ReturnsAsync((Expression<Func<SecurityBooking, bool>> filter,
                        Func<IQueryable<SecurityBooking>, IOrderedQueryable<SecurityBooking>> orderBy,
                        Expression<Func<SecurityBooking, object>>[] includes) =>
                    _bookings.AsQueryable().Where(filter));
            _bookingRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityBooking>())).Returns(Task.CompletedTask);

            _mtmRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync((Expression<Func<MarkToMarketInstrument, bool>> pred) => _mtmInstruments.AsQueryable().Where(pred).ToList());
            _mtmRepo.Setup(r => r.AddAsync(It.IsAny<MarkToMarketInstrument>()))
                .Callback<MarkToMarketInstrument>(m =>
                {
                    if (m.Id == Guid.Empty)
                        m.Id = Guid.NewGuid();
                    _mtmInstruments.Add(m);
                })
                .ReturnsAsync((MarkToMarketInstrument m) => m);
            _mtmRepo.Setup(r => r.UpdateAsync(It.IsAny<MarkToMarketInstrument>())).Returns(Task.CompletedTask);

            _snapshotRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<MarketDataSnapshot, bool>>>()))
                .ReturnsAsync((Expression<Func<MarketDataSnapshot, bool>> pred) => _snapshots.AsQueryable().Where(pred).FirstOrDefault());
            _snapshotRepo.Setup(r => r.AddAsync(It.IsAny<MarketDataSnapshot>()))
                .Callback<MarketDataSnapshot>(s => _snapshots.Add(s))
                .ReturnsAsync((MarketDataSnapshot s) => s);
            _snapshotRepo.Setup(r => r.UpdateAsync(It.IsAny<MarketDataSnapshot>())).Returns(Task.CompletedTask);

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
        // MetaInfo defaults to a serialized SubmitModel so ApproveRequest (which deserializes it)
        // has something valid to work with even when the caller doesn't care about its content.
        private MarkToMarketRequest SeedExistingRequest(RequestStatus status, MarkToMarketSecuritiesModel metaModel = null)
        {
            var request = new MarkToMarketRequest
            {
                Id = Guid.NewGuid(),
                RequestStatus = status,
                BatchId = Guid.NewGuid(),
                RequestType = RequestType.Create,
                MetaInfo = JsonSerializer.Serialize(metaModel ?? SubmitModel(null), JsonOptions)
            };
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

        // ── Approve ──────────────────────────────────────────────────────────────────

        [Fact]
        public async Task ApproveRequest_NotFound_Throws()
            => await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(Guid.NewGuid(), User()));

        [Fact]
        public async Task ApproveRequest_Draft_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.Draft);
            await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(existing.Id, User()));
        }

        [Fact]
        public async Task ApproveRequest_AlreadyApproved_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.Approved);
            await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(existing.Id, User()));
        }

        [Fact]
        public async Task ApproveRequest_AlreadyRejected_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.InIssue);
            await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(existing.Id, User()));
        }

        [Fact]
        public async Task ApproveRequest_Create_NewInstrument_AddsMtmInstrumentAndApprovesRequest()
        {
            var product = new Product { Id = Guid.NewGuid(), SecurityName = "FGN 12% 2028", SecurityCode = "FGN001", State = ProductState.Active };
            _products.Add(product);
            _bookings.Add(new SecurityBooking { Id = Guid.NewGuid(), ProductId = product.Id, Price = 50m, FaceValue = 1_000_000m });

            var existing = SeedExistingRequest(RequestStatus.InReview, SubmitModel(null, newPrice: 55m));

            var result = await _service.ApproveRequest(existing.Id, User(super: true));

            Assert.True(result.Succeeded);
            Assert.Equal(RequestStatus.Approved, existing.RequestStatus);
            var instrument = Assert.Single(_mtmInstruments);
            Assert.Equal("FGN 12% 2028", instrument.InstrumentName);
            Assert.Equal(55m, instrument.NewPrice);
            Assert.Equal(existing.Id, instrument.MarkToMarketRequestId);
            Assert.Single(_snapshots); // IsActive defaults true, so approval queues it for EOD valuation
        }

        [Fact]
        public async Task ApproveRequest_MultiBookingInstrument_DoesNotValueAtApproval_NoWrongBookingMtm()
        {
            // Approval must NOT value the position — it only stores the price and queues for EOD. The old
            // code computed MtmAdjustmentAmount = fairValue − bookValue against the single largest-|position|
            // booking, so a big short dominated: a −40,000,000 short at price 104 produced a nonsensical
            // −1,600,000. With the fix the instrument record carries 0 (the EOD engine computes the real
            // per-booking movement into SecurityValuationEodEntry).
            var product = new Product { Id = Guid.NewGuid(), SecurityName = "FGN 12% 2028", SecurityCode = "FGN001", State = ProductState.Active };
            _products.Add(product);
            _bookings.Add(new SecurityBooking { Id = Guid.NewGuid(), ProductId = product.Id, Price = 102m, FaceValue = 10_000_000m, Position = 10_000_000m });
            _bookings.Add(new SecurityBooking { Id = Guid.NewGuid(), ProductId = product.Id, Price = 103m, FaceValue = -40_000_000m, Position = -40_000_000m }); // largest |position|

            var existing = SeedExistingRequest(RequestStatus.InReview, SubmitModel(null, newPrice: 104m));

            await _service.ApproveRequest(existing.Id, User(super: true));

            var instrument = Assert.Single(_mtmInstruments);
            Assert.Equal(104m, instrument.NewPrice);
            Assert.Equal(0m, instrument.MtmAdjustmentAmount);   // not −1,600,000 from the short
            Assert.Equal(0m, instrument.GainOrLossAmount);
        }

        [Fact]
        public async Task ApproveRequest_Create_ExistingMtmForSameInstrumentAndDate_UpdatesInPlace()
        {
            var product = new Product { Id = Guid.NewGuid(), SecurityName = "FGN 12% 2028", SecurityCode = "FGN001", State = ProductState.Active };
            _products.Add(product);
            _bookings.Add(new SecurityBooking { Id = Guid.NewGuid(), ProductId = product.Id, Price = 50m, FaceValue = 1_000_000m });

            var revalDate = DateOnly.FromDateTime(DateTime.UtcNow);
            var existingInstrument = new MarkToMarketInstrument { Id = Guid.NewGuid(), InstrumentName = "FGN 12% 2028", RevaluationDate = revalDate, NewPrice = 50m };
            _mtmInstruments.Add(existingInstrument);

            var existing = SeedExistingRequest(RequestStatus.InReview, SubmitModel(null, newPrice: 60m));

            await _service.ApproveRequest(existing.Id, User(super: true));

            var instrument = Assert.Single(_mtmInstruments); // updated in place, not duplicated
            Assert.Equal(existingInstrument.Id, instrument.Id);
            Assert.Equal(60m, instrument.NewPrice);
        }

        [Fact]
        public async Task ApproveRequest_Create_DoesNotWriteValuationStateOntoBooking()
        {
            // Per the MTM Price Update PRD ("No immediate valuation on upload" / "EOD-driven
            // valuation execution"), approval must only store the price and queue it for EOD —
            // MarkToMarketProcessor's EOD run is the only place booking valuation state
            // (Mtm_Adjustment_Amount, BookValue, etc.) may change.
            var product = new Product { Id = Guid.NewGuid(), SecurityName = "FGN 12% 2028", SecurityCode = "FGN001", State = ProductState.Active };
            _products.Add(product);
            var booking = new SecurityBooking { Id = Guid.NewGuid(), ProductId = product.Id, Price = 50m, FaceValue = 1_000_000m, Mtm_Adjustment_Amount = 12_345m };
            _bookings.Add(booking);

            var existing = SeedExistingRequest(RequestStatus.InReview, SubmitModel(null, newPrice: 55m));

            await _service.ApproveRequest(existing.Id, User(super: true));

            Assert.Equal(12_345m, booking.Mtm_Adjustment_Amount); // untouched by approval
            _bookingRepo.Verify(r => r.UpdateAsync(It.IsAny<SecurityBooking>()), Times.Never);
        }

        [Fact]
        public async Task ApproveRequest_Create_InactiveInstrument_Throws()
        {
            var product = new Product { Id = Guid.NewGuid(), SecurityName = "FGN 12% 2028", SecurityCode = "FGN001", State = ProductState.Inactive };
            _products.Add(product);

            var existing = SeedExistingRequest(RequestStatus.InReview, SubmitModel(null));

            await Assert.ThrowsAsync<ValidationException>(() => _service.ApproveRequest(existing.Id, User(super: true)));
        }

        // ── Reject ───────────────────────────────────────────────────────────────────

        [Fact]
        public async Task RejectRequest_NotFound_Throws()
            => await Assert.ThrowsAsync<ValidationException>(() =>
                _service.RejectRequest(Guid.NewGuid(), User(), new RejectRequestModel("bad")));

        [Fact]
        public async Task RejectRequest_Draft_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.Draft);
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.RejectRequest(existing.Id, User(), new RejectRequestModel("bad")));
        }

        [Fact]
        public async Task RejectRequest_AlreadyApproved_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.Approved);
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.RejectRequest(existing.Id, User(), new RejectRequestModel("bad")));
        }

        [Fact]
        public async Task RejectRequest_AlreadyRejected_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.InIssue);
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.RejectRequest(existing.Id, User(), new RejectRequestModel("bad")));
        }

        [Fact]
        public async Task RejectRequest_InReview_SetsInIssueWithReasonAndComment()
        {
            var existing = SeedExistingRequest(RequestStatus.InReview);
            var user = User();

            var result = await _service.RejectRequest(existing.Id, user, new RejectRequestModel("Price looks wrong"));

            Assert.True(result.Succeeded);
            Assert.Equal(RequestStatus.InIssue, existing.RequestStatus);
            Assert.Equal("Price looks wrong", existing.Reason);
            Assert.Equal(user.UserId, existing.Approved_By_Id);
            Assert.Contains("rejected", existing.LastComment, StringComparison.OrdinalIgnoreCase);
            _requestRepo.Verify(r => r.UpdateAsync(existing), Times.Once);
        }

        [Fact]
        public async Task RejectRequest_WithRouteTo_UpdatesInitiator()
        {
            var existing = SeedExistingRequest(RequestStatus.InReview);
            var routeTo = new BasicUserInfo { UserId = Guid.NewGuid(), FullName = "Second Maker" };

            await _service.RejectRequest(existing.Id, User(), new RejectRequestModel("Needs fixing") { RouteTo = routeTo });

            Assert.Equal(routeTo.UserId, existing.InitiatorId);
            Assert.Equal("Second Maker", existing.InitiatorName);
        }

        // ── Withdraw ─────────────────────────────────────────────────────────────────

        [Fact]
        public async Task WithdrawRequest_NotFound_Throws()
            => await Assert.ThrowsAsync<ValidationException>(() =>
                _service.WithdrawRequest(Guid.NewGuid(), User()));

        [Fact]
        public async Task WithdrawRequest_Draft_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.Draft);
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.WithdrawRequest(existing.Id, User()));
        }

        [Fact]
        public async Task WithdrawRequest_Approved_Throws()
        {
            var existing = SeedExistingRequest(RequestStatus.Approved);
            await Assert.ThrowsAsync<ValidationException>(() =>
                _service.WithdrawRequest(existing.Id, User()));
        }

        [Theory]
        [InlineData(RequestStatus.InReview)]
        [InlineData(RequestStatus.InIssue)]
        public async Task WithdrawRequest_InReviewOrRejected_SetsDraft(RequestStatus status)
        {
            var existing = SeedExistingRequest(status);

            var result = await _service.WithdrawRequest(existing.Id, User());

            Assert.True(result.Succeeded);
            Assert.Equal(existing.Id, result.Data);
            Assert.Equal(RequestStatus.Draft, existing.RequestStatus);
            _requestRepo.Verify(r => r.UpdateAsync(existing), Times.Once);
        }
    }
}
