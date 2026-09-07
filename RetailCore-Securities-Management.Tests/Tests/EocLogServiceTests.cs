using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Util;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// The external activity-log platform marks a stage "completed" from the SUCCESSFUL count, so an EOD
    /// stage that ends successfully having processed nothing (no eligible records, or records that all
    /// needed no action) must still report a positive count — a 0/0 publish would leave the stage stuck
    /// as not-completed and stall the chain. EocLogService.PublishEocActivityLog normalizes an
    /// ended + successful + 0-success + 0-failed publish to 1/1; every other publish passes through
    /// untouched, so a genuinely failed or partially-failed run still reports its true counts.
    /// </summary>
    public class EocLogServiceTests
    {
        private readonly Mock<IHttpHelper> _httpHelper = new();
        private readonly Mock<IEodAuditLogService> _auditLog = new();
        private PublishActivityLogModel? _captured;

        private EocLogService CreateSut()
        {
            _httpHelper
                .Setup(h => h.PostData<PublishAcivityLogResponse>(It.IsAny<object>(), It.IsAny<string>(), It.IsAny<string>()))
                .Callback<object, string, string>((m, url, token) => _captured = m as PublishActivityLogModel)
                .ReturnsAsync((true, "ok", new PublishAcivityLogResponse { success = true }));
            _auditLog
                .Setup(a => a.AuditLogEODValues(It.IsAny<string>(), It.IsAny<LogData>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);
            return new EocLogService(_auditLog.Object, new Mock<ILogger<AuditLogService>>().Object, _httpHelper.Object);
        }

        private static EocActivityLogModel Model(bool ended, bool success, int totalSuccessful, int totalFailed) => new()
        {
            RequestModel = new EocRequestModel(),
            AuditLogToken = "Null",
            LogLevel = "Info",
            ImpactedDatabaseTables = new List<string>(),
            ActivityStatus = success ? "Successful" : "Failed",
            LogMessage = "test",
            HasActivityRunEnded = ended,
            IsSuccess = success,
            TotalSuccessful = totalSuccessful,
            TotalFailed = totalFailed,
        };

        private LogData PublishedLog => Assert.Single(_captured!.logData);

        [Fact]
        public async Task EndedSuccessful_NoRecords_PublishesOneSuccessOfOne()
        {
            // The user's requirement: no record to process => successful = 1, totalCount = 1.
            var sut = CreateSut();
            await sut.PublishEocActivityLog(Model(ended: true, success: true, totalSuccessful: 0, totalFailed: 0));
            Assert.Equal(1, PublishedLog.totalSuccessful);
            Assert.Equal(0, PublishedLog.totalFailed);
            Assert.Equal(1, PublishedLog.totalCount);
        }

        [Fact]
        public async Task NotEnded_ZeroCounts_StayZero()
        {
            // An intermediate / "Initiated" publish (run has NOT ended) must not be inflated to 1/1.
            var sut = CreateSut();
            await sut.PublishEocActivityLog(Model(ended: false, success: true, totalSuccessful: 0, totalFailed: 0));
            Assert.Equal(0, PublishedLog.totalSuccessful);
            Assert.Equal(0, PublishedLog.totalCount);
        }

        [Fact]
        public async Task EndedButFailed_ZeroCounts_NotInflated()
        {
            // A FAILED run with no tallies must not be reported as 1 success (that would falsely mark it
            // completed). It stays 0/0 so the platform can see it did not complete successfully.
            var sut = CreateSut();
            await sut.PublishEocActivityLog(Model(ended: true, success: false, totalSuccessful: 0, totalFailed: 0));
            Assert.Equal(0, PublishedLog.totalSuccessful);
            Assert.Equal(0, PublishedLog.totalCount);
        }

        [Fact]
        public async Task RealCounts_PassThroughUntouched()
        {
            // A run that actually did work reports its true tallies; the synthetic bump never applies.
            var sut = CreateSut();
            await sut.PublishEocActivityLog(Model(ended: true, success: true, totalSuccessful: 5, totalFailed: 2));
            Assert.Equal(5, PublishedLog.totalSuccessful);
            Assert.Equal(2, PublishedLog.totalFailed);
            Assert.Equal(7, PublishedLog.totalCount);
        }
    }
}
