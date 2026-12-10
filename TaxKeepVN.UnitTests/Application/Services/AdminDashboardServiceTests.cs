using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using TaxKeepVN.Application.DTOs.AdminDashboard;
using TaxKeepVN.Application.Exceptions;
using TaxKeepVN.Application.Service.Implementations;
using TaxKeepVN.Application.Service.Interfaces;
using TaxKeepVN.Domain.Entities;
using TaxKeepVN.Domain.Enums;
using TaxKeepVN.Domain.IRepositories;
using Xunit;

namespace TaxKeepVN.UnitTests.Application.Services
{
    public class AdminDashboardServiceTests
    {
        private readonly Mock<IUnitOfWork> _mockUnitOfWork;
        private readonly Mock<IRedisCacheService> _mockRedis;
        private readonly AdminDashboardService _service;

        private List<AdminDashboardConfiguration> _configs = new();
        private List<User> _users = new();
        private List<ExpertProfile> _expertProfiles = new();
        private List<ExpertSlot> _expertSlots = new();
        private List<Specialization> _specializations = new();
        private List<UserSubscription> _subscriptions = new();
        private List<SubscriptionPlan> _plans = new();
        private List<EscrowTransaction> _escrows = new();
        private List<Booking> _bookings = new();
        private List<ExpertReview> _reviews = new();
        private List<TaxSettlementDossier> _dossiers = new();
        private List<TaxPeriod> _taxPeriods = new();
        private List<Document> _documents = new();
        private List<Dependent> _dependents = new();
        private List<DependentGroupCatalog> _dependentGroups = new();
        private List<SubscriptionQuotaUsage> _quotaUsages = new();
        private List<ExpertApplication> _expertApplications = new();
        private List<ExpertApplicationCertificate> _certificates = new();
        private List<BookingDispute> _disputes = new();
        private List<WithdrawalRequest> _withdrawals = new();
        private List<UserWallet> _wallets = new();
        private List<WalletTransaction> _walletTransactions = new();

        public AdminDashboardServiceTests()
        {
            _mockUnitOfWork = new Mock<IUnitOfWork>();
            _mockRedis = new Mock<IRedisCacheService>();

            SetupRepo(() => _configs);
            SetupRepo(() => _users);
            SetupRepo(() => _expertProfiles);
            SetupRepo(() => _expertSlots);
            SetupRepo(() => _specializations);
            SetupRepo(() => _subscriptions);
            SetupRepo(() => _plans);
            SetupRepo(() => _escrows);
            SetupRepo(() => _bookings);
            SetupRepo(() => _reviews);
            SetupRepo(() => _dossiers);
            SetupRepo(() => _taxPeriods);
            SetupRepo(() => _documents);
            SetupRepo(() => _dependents);
            SetupRepo(() => _dependentGroups);
            SetupRepo(() => _quotaUsages);
            SetupRepo(() => _expertApplications);
            SetupRepo(() => _certificates);
            SetupRepo(() => _disputes);
            SetupRepo(() => _withdrawals);
            SetupRepo(() => _wallets);
            SetupRepo(() => _walletTransactions);

            _service = new AdminDashboardService(_mockUnitOfWork.Object, _mockRedis.Object);
        }

        private void SetupRepo<T>(Func<List<T>> sourceProvider) where T : class
        {
            var repo = new Mock<IGenericRepository<T>>();
            repo.Setup(r => r.GetAllAsync())
                .ReturnsAsync(() => sourceProvider().ToList());
            repo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<T, bool>>>()))
                .ReturnsAsync((Expression<Func<T, bool>> expr) =>
                {
                    var compiled = expr.Compile();
                    return sourceProvider().Where(compiled).ToList();
                });
            repo.Setup(r => r.AddAsync(It.IsAny<T>()))
                .Callback<T>(item => sourceProvider().Add(item))
                .Returns(Task.CompletedTask);
            repo.Setup(r => r.Update(It.IsAny<T>()));

            _mockUnitOfWork.Setup(u => u.Repository<T>()).Returns(repo.Object);
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  1. CONFIG TESTS (ZERO-HARDCODE)
        // ══════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task GetConfigAsync_NoRowInDb_ReturnsDefaultValues()
        {
            var cfg = await _service.GetConfigAsync();

            cfg.DefaultDateRangeDays.Should().Be(30);
            cfg.MaxDateRangeDays.Should().Be(365);
            cfg.DefaultTrendGranularity.Should().Be("DAY");
            cfg.TopExpertsLimit.Should().Be(5);
            cfg.CacheTtlSeconds.Should().Be(120);
            cfg.EnabledWidgets.Should().Contain(new[] { "overview", "action_queue", "revenue_trends", "operations", "top_performers" });
        }

        [Fact]
        public async Task UpdateConfigAsync_ValidConfig_SavesAndInvalidatesRedisPrefix()
        {
            var request = new AdminDashboardConfigDto
            {
                DefaultDateRangeDays = 14,
                MaxDateRangeDays = 180,
                DefaultTrendGranularity = "week",
                TopExpertsLimit = 8,
                TopPlansLimit = 3,
                RecentActivitiesLimit = 15,
                PendingExpertAppWarningThreshold = 2,
                PendingWithdrawalWarningThreshold = 4,
                OpenDisputeWarningThreshold = 1,
                FlaggedReviewWarningThreshold = 2,
                PendingAiGroupWarningThreshold = 1,
                PendingWithdrawalSlaHours = 12,
                ExpertAppSlaHours = 24,
                LowOcrConfidenceWarningRatePercent = 10m,
                HighValueWithdrawalAlertVnd = 3000000m,
                QuotaNearLimitPercent = 75,
                CacheTtlSeconds = 60,
                EnabledWidgets = new List<string> { "overview", "action_queue", "invalid_widget" }
            };

            var updated = await _service.UpdateConfigAsync(request);

            updated.DefaultDateRangeDays.Should().Be(14);
            updated.DefaultTrendGranularity.Should().Be("WEEK");
            updated.TopExpertsLimit.Should().Be(8);
            updated.EnabledWidgets.Should().BeEquivalentTo(new[] { "overview", "action_queue" });

            _configs.Should().HaveCount(1);
            _mockUnitOfWork.Verify(u => u.SaveChangesAsync(), Times.Once);
            _mockRedis.Verify(r => r.RemoveByPrefixAsync("taxkeep:admin_dashboard:"), Times.Once);
        }

        [Fact]
        public async Task UpdateConfigAsync_DefaultDaysGreaterThanMaxDays_ThrowsBadRequest()
        {
            var request = new AdminDashboardConfigDto
            {
                DefaultDateRangeDays = 120,
                MaxDateRangeDays = 60
            };

            var ex = await Assert.ThrowsAsync<BadRequestException>(() => _service.UpdateConfigAsync(request));
            ex.ErrorCode.Should().Be("INVALID_CONFIG");
        }

        [Fact]
        public async Task ResetConfigToDefaultsAsync_RestoresDefaultConfiguration()
        {
            _configs.Add(new AdminDashboardConfiguration
            {
                Id = 1,
                DefaultDateRangeDays = 7,
                TopExpertsLimit = 20,
                CacheTtlSeconds = 0
            });

            var reset = await _service.ResetConfigToDefaultsAsync();

            reset.DefaultDateRangeDays.Should().Be(30);
            reset.TopExpertsLimit.Should().Be(5);
            reset.CacheTtlSeconds.Should().Be(120);
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  2. OVERVIEW TESTS
        // ══════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task GetOverviewAsync_CalculatesPlatformRevenueGrowthAndKpisAccurately()
        {
            var now = DateTimeOffset.UtcNow;
            var from = now.AddDays(-10);
            var prevPoint = now.AddDays(-15);

            _users.AddRange(new[]
            {
                new User { UserId = Guid.NewGuid(), UserRole = "taxpayer", IsEmailVerified = true, CreatedAt = now.AddDays(-2) },
                new User { UserId = Guid.NewGuid(), UserRole = "expert", IsEmailVerified = true, CreatedAt = now.AddDays(-3) },
                new User { UserId = Guid.NewGuid(), UserRole = "taxpayer", IsEmailVerified = false, CreatedAt = prevPoint }
            });
            _expertProfiles.Add(new ExpertProfile { Id = Guid.NewGuid(), UserId = _users[1].UserId, IsActive = true });

            _subscriptions.AddRange(new[]
            {
                new UserSubscription { Id = Guid.NewGuid(), UserId = _users[0].UserId, AmountPaid = 200000m, PaymentStatus = "paid", Status = "active", CreatedAt = now.AddDays(-1) },
                new UserSubscription { Id = Guid.NewGuid(), UserId = _users[2].UserId, AmountPaid = 100000m, PaymentStatus = "paid", Status = "active", CreatedAt = prevPoint }
            });

            _escrows.AddRange(new[]
            {
                new EscrowTransaction { Id = Guid.NewGuid(), Amount = 500000m, CommissionAmount = 50000m, ExpertReceivable = 450000m, EscrowStatus = EscrowStatus.Settled, PaidAt = now.AddDays(-1) },
                new EscrowTransaction { Id = Guid.NewGuid(), Amount = 300000m, CommissionAmount = 30000m, ExpertReceivable = 270000m, EscrowStatus = EscrowStatus.HeldInEscrow, PaidAt = now.AddDays(-2) }
            });

            _bookings.AddRange(new[]
            {
                new Booking { Id = Guid.NewGuid(), Status = BookingStatus.COMPLETED, CreatedAt = now.AddDays(-2) },
                new Booking { Id = Guid.NewGuid(), Status = BookingStatus.CANCELLED_BY_USER, CreatedAt = now.AddDays(-1) }
            });

            _reviews.Add(new ExpertReview { Id = Guid.NewGuid(), Rating = 5, IsPublished = true });

            var result = await _service.GetOverviewAsync(from, now, comparePrevious: true, bypassCache: true);

            result.Users.TotalUsers.Should().Be(3);
            result.Users.NewUsersInPeriod.Should().Be(2);
            result.Users.NewUsersGrowthPercent.Should().Be(100m); // 2 vs 1
            result.Users.ActiveExperts.Should().Be(1);

            result.Revenue.SubscriptionRevenue.Should().Be(200000m);
            result.Revenue.PlatformCommissionRevenue.Should().Be(80000m);
            result.Revenue.TotalPlatformRevenue.Should().Be(280000m);
            result.Revenue.ConsultationGmv.Should().Be(800000m);
            result.Revenue.CurrentEscrowHeldAmount.Should().Be(300000m);
            result.Revenue.TotalPlatformRevenueGrowthPercent.Should().Be(180m); // 280k vs 100k

            result.Consultations.TotalBookingsInPeriod.Should().Be(2);
            result.Consultations.CompletedBookings.Should().Be(1);
            result.Consultations.CompletionRatePercent.Should().Be(50m);
            result.Consultations.AverageExpertRating.Should().Be(5m);
        }

        [Fact]
        public async Task GetOverviewAsync_RangeExceedsConfiguredMaxDays_ThrowsBadRequest()
        {
            _configs.Add(new AdminDashboardConfiguration { Id = 1, DefaultDateRangeDays = 10, MaxDateRangeDays = 30 });
            var now = DateTimeOffset.UtcNow;

            var ex = await Assert.ThrowsAsync<BadRequestException>(() =>
                _service.GetOverviewAsync(now.AddDays(-45), now, bypassCache: true));

            ex.ErrorCode.Should().Be("DATE_RANGE_EXCEEDED");
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  3. ACTION QUEUE TESTS
        // ══════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task GetActionQueueAsync_RespectsDynamicThresholdsAndSlaHours()
        {
            _configs.Add(new AdminDashboardConfiguration
            {
                Id = 1,
                PendingExpertAppWarningThreshold = 2,
                PendingWithdrawalWarningThreshold = 2,
                OpenDisputeWarningThreshold = 1,
                FlaggedReviewWarningThreshold = 1,
                PendingAiGroupWarningThreshold = 1,
                ExpertAppSlaHours = 24,
                PendingWithdrawalSlaHours = 12,
                HighValueWithdrawalAlertVnd = 2000000m
            });

            var now = DateTimeOffset.UtcNow;
            _expertApplications.Add(new ExpertApplication
            {
                Id = Guid.NewGuid(),
                Status = ExpertApplicationStatus.PendingReview,
                SubmittedAt = now.AddHours(-30) // quá hạn SLA 24h -> CRITICAL
            });
            _withdrawals.Add(new WithdrawalRequest
            {
                Id = Guid.NewGuid(),
                Status = "PENDING",
                Amount = 3000000m, // vượt ngưỡng HighValue 2M -> CRITICAL
                CreatedAt = now.AddHours(-2)
            });
            _dependentGroups.Add(new DependentGroupCatalog
            {
                Code = "AI_NEW_GROUP",
                IsActive = false,
                Source = "AI"
            });

            var queue = await _service.GetActionQueueAsync(bypassCache: true);

            queue.OverallSeverity.Should().Be("CRITICAL");
            queue.TotalPendingItems.Should().Be(3);

            var appItem = queue.Items.First(i => i.Key == "PENDING_EXPERT_APPLICATIONS");
            appItem.OverdueSlaCount.Should().Be(1);
            appItem.Severity.Should().Be("CRITICAL");

            var wdItem = queue.Items.First(i => i.Key == "PENDING_WITHDRAWALS");
            wdItem.HighValueCount.Should().Be(1);
            wdItem.TotalAmountVnd.Should().Be(3000000m);
            wdItem.Severity.Should().Be("CRITICAL");

            var aiGroupItem = queue.Items.First(i => i.Key == "PENDING_AI_DEPENDENT_GROUPS");
            aiGroupItem.PendingCount.Should().Be(1);
            aiGroupItem.Severity.Should().Be("WARNING");
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  4. REVENUE TRENDS & OPERATIONS & TOP PERFORMERS TESTS
        // ══════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task GetRevenueTrendsAsync_InvalidGranularity_ThrowsBadRequest()
        {
            var ex = await Assert.ThrowsAsync<BadRequestException>(() =>
                _service.GetRevenueTrendsAsync(granularity: "YEAR", bypassCache: true));

            ex.ErrorCode.Should().Be("INVALID_GRANULARITY");
        }

        [Fact]
        public async Task GetOperationsMetricsAsync_FlagsLowOcrConfidenceAndQuotaNearLimit()
        {
            _configs.Add(new AdminDashboardConfiguration
            {
                Id = 1,
                LowOcrConfidenceWarningRatePercent = 20m,
                QuotaNearLimitPercent = 80
            });

            var now = DateTime.UtcNow;
            _documents.AddRange(new[]
            {
                new Document { Id = Guid.NewGuid(), DocTypeCode = "MEDICAL_RECEIPT", Status = "CONFIRMED", IsPassedThreshold = true, OverallConfidence = 0.92m, CreatedAt = now.AddDays(-1) },
                new Document { Id = Guid.NewGuid(), DocTypeCode = "MEDICAL_RECEIPT", Status = "EXTRACTED", IsPassedThreshold = false, OverallConfidence = 0.45m, CreatedAt = now.AddDays(-1) }
            });

            var userId = Guid.NewGuid();
            var currentMonth = DateTimeOffset.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            _subscriptions.Add(new UserSubscription
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Status = "active",
                SnapshotMaxAiQuestionsPerMonth = 100,
                SnapshotMaxOcrScansPerMonth = 10
            });
            _quotaUsages.Add(new SubscriptionQuotaUsage
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                PeriodMonth = currentMonth,
                AiQuestionsUsed = 85, // 85% >= 80%
                OcrScansUsed = 5      // 50% < 80%
            });

            var ops = await _service.GetOperationsMetricsAsync(taxYear: 2025, bypassCache: true);

            ops.OcrHealth.TotalDocumentsInPeriod.Should().Be(2);
            ops.OcrHealth.LowConfidenceRatePercent.Should().Be(50m);
            ops.OcrHealth.IsLowConfidenceWarning.Should().BeTrue();
            ops.AiQuota.UsersNearAiLimitCount.Should().Be(1);
            ops.AiQuota.UsersNearOcrLimitCount.Should().Be(0);
        }

        [Fact]
        public async Task GetTopPerformersAsync_RespectsConfiguredTopExpertsAndRecentLimits()
        {
            _configs.Add(new AdminDashboardConfiguration
            {
                Id = 1,
                TopExpertsLimit = 1,
                RecentActivitiesLimit = 2
            });

            var now = DateTimeOffset.UtcNow;
            var u1 = new User { UserId = Guid.NewGuid(), FullName = "Expert A" };
            var u2 = new User { UserId = Guid.NewGuid(), FullName = "Expert B" };
            _users.AddRange(new[] { u1, u2 });

            var ep1 = new ExpertProfile { Id = Guid.NewGuid(), UserId = u1.UserId, JobTitle = "CPA", Rating = 4.9m };
            var ep2 = new ExpertProfile { Id = Guid.NewGuid(), UserId = u2.UserId, JobTitle = "Tax Advisor", Rating = 4.5m };
            _expertProfiles.AddRange(new[] { ep1, ep2 });

            var slot1 = new ExpertSlot { Id = Guid.NewGuid(), ExpertProfileId = ep1.Id };
            var slot2 = new ExpertSlot { Id = Guid.NewGuid(), ExpertProfileId = ep2.Id };
            _expertSlots.AddRange(new[] { slot1, slot2 });

            var b1 = new Booking { Id = Guid.NewGuid(), ExpertSlotId = slot1.Id, SpecializationId = 1, Fee = 500000m, Status = BookingStatus.COMPLETED, CreatedAt = now.AddDays(-1) };
            var b2 = new Booking { Id = Guid.NewGuid(), ExpertSlotId = slot2.Id, SpecializationId = 1, Fee = 200000m, Status = BookingStatus.COMPLETED, CreatedAt = now.AddDays(-1) };
            _bookings.AddRange(new[] { b1, b2 });

            _escrows.AddRange(new[]
            {
                new EscrowTransaction { Id = Guid.NewGuid(), BookingId = b1.Id, Amount = 500000m, CommissionAmount = 50000m, ExpertReceivable = 450000m, EscrowStatus = EscrowStatus.Settled },
                new EscrowTransaction { Id = Guid.NewGuid(), BookingId = b2.Id, Amount = 200000m, CommissionAmount = 20000m, ExpertReceivable = 180000m, EscrowStatus = EscrowStatus.Settled }
            });

            _withdrawals.AddRange(new[]
            {
                new WithdrawalRequest { Id = Guid.NewGuid(), UserId = u1.UserId, Amount = 100000m, BankName = "VCB", Status = "PENDING", CreatedAt = now.AddHours(-1) },
                new WithdrawalRequest { Id = Guid.NewGuid(), UserId = u2.UserId, Amount = 200000m, BankName = "TCB", Status = "PENDING", CreatedAt = now.AddHours(-2) },
                new WithdrawalRequest { Id = Guid.NewGuid(), UserId = u1.UserId, Amount = 300000m, BankName = "MB", Status = "PENDING", CreatedAt = now.AddHours(-3) }
            });

            var result = await _service.GetTopPerformersAsync(bypassCache: true);

            result.TopExperts.Should().HaveCount(1);
            result.TopExperts[0].FullName.Should().Be("Expert A");
            result.TopExperts[0].NetRevenueInPeriod.Should().Be(450000m);
            result.RecentActivities.Should().HaveCount(2);
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  5. REGRESSION TESTS FOR 4 REPORTED BUGS
        // ══════════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task GetActionQueueAsync_PendingCertificates_OnlyCountsCertificatesOfPendingReviewApplications()
        {
            var pendingAppId = Guid.NewGuid();
            var rejectedAppId = Guid.NewGuid();
            var draftAppId = Guid.NewGuid();

            _expertApplications.AddRange(new[]
            {
                new ExpertApplication { Id = pendingAppId, Status = ExpertApplicationStatus.PendingReview, SubmittedAt = DateTimeOffset.UtcNow.AddHours(-1) },
                new ExpertApplication { Id = rejectedAppId, Status = ExpertApplicationStatus.Rejected, SubmittedAt = DateTimeOffset.UtcNow.AddDays(-5) },
                new ExpertApplication { Id = draftAppId, Status = ExpertApplicationStatus.Draft, CreatedAt = DateTimeOffset.UtcNow.AddDays(-2) }
            });

            _certificates.AddRange(new[]
            {
                new ExpertApplicationCertificate { Id = Guid.NewGuid(), ApplicationId = pendingAppId, VerificationStatus = CertificateVerificationStatus.PendingVerification },
                new ExpertApplicationCertificate { Id = Guid.NewGuid(), ApplicationId = rejectedAppId, VerificationStatus = CertificateVerificationStatus.PendingVerification },
                new ExpertApplicationCertificate { Id = Guid.NewGuid(), ApplicationId = draftAppId, VerificationStatus = CertificateVerificationStatus.PendingVerification }
            });

            var queue = await _service.GetActionQueueAsync(bypassCache: true);

            var certItem = queue.Items.First(i => i.Key == "PENDING_EXPERT_CERTIFICATES");
            certItem.PendingCount.Should().Be(1);
        }

        [Fact]
        public async Task GetOverviewAndRevenueTrends_IncludesSubscriptionRefundWithoutErasingPurchaseDayRevenue()
        {
            var buyTime = new DateTimeOffset(2026, 11, 20, 4, 0, 0, TimeSpan.Zero);    // 2026-11-20 11:00 VN
            var refundTime = new DateTimeOffset(2026, 11, 25, 4, 0, 0, TimeSpan.Zero); // 2026-11-25 11:00 VN
            var subId = Guid.NewGuid();

            _subscriptions.Add(new UserSubscription
            {
                Id = subId,
                UserId = Guid.NewGuid(),
                AmountPaid = 990000m,
                PaymentStatus = "refunded",
                Status = "cancelled",
                CreatedAt = buyTime,
                UpdatedAt = refundTime
            });

            _walletTransactions.Add(new WalletTransaction
            {
                Id = Guid.NewGuid(),
                ReferenceId = subId,
                TransactionType = "SUBSCRIPTION_REFUND",
                Amount = 990000m,
                CreatedAt = refundTime
            });

            var from = new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero);
            var to = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);

            var overview = await _service.GetOverviewAsync(from, to, comparePrevious: false, bypassCache: true);
            overview.Revenue.SubscriptionRevenue.Should().Be(990000m);
            overview.Revenue.TotalRefundedAmount.Should().Be(990000m);

            var trends = await _service.GetRevenueTrendsAsync(from, to, granularity: "DAY", bypassCache: true);
            var buyBucket = trends.TimeSeries.First(p => p.PeriodLabel == "2026-11-20");
            buyBucket.SubscriptionRevenue.Should().Be(990000m);
            buyBucket.RefundedAmount.Should().Be(0m);

            var refundBucket = trends.TimeSeries.First(p => p.PeriodLabel == "2026-11-25");
            refundBucket.RefundedAmount.Should().Be(990000m);
        }

        [Fact]
        public async Task GetRevenueTrendsAsync_BucketsEarlyMorningVietnamTimeIntoCorrectVietnamDate()
        {
            // 2026-11-30 19:00 UTC == 2026-12-01 02:00 giờ Việt Nam (UTC+7)
            var earlyMorningVn = new DateTimeOffset(2026, 11, 30, 19, 0, 0, TimeSpan.Zero);

            _subscriptions.Add(new UserSubscription
            {
                Id = Guid.NewGuid(),
                UserId = Guid.NewGuid(),
                AmountPaid = 49000m,
                PaymentStatus = "paid",
                Status = "active",
                CreatedAt = earlyMorningVn
            });

            var from = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
            var to = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

            var trends = await _service.GetRevenueTrendsAsync(from, to, granularity: "DAY", bypassCache: true);

            trends.TimeSeries.Should().ContainSingle();
            trends.TimeSeries[0].PeriodLabel.Should().Be("2026-12-01");
            trends.TimeSeries[0].SubscriptionRevenue.Should().Be(49000m);
        }

        [Fact]
        public async Task GetTopPerformersAsync_MultipleEscrowsForSameBooking_DoesNotThrowAndAggregatesProperly()
        {
            var now = DateTimeOffset.UtcNow;
            var user = new User { UserId = Guid.NewGuid(), FullName = "Expert Retry" };
            _users.Add(user);

            var ep = new ExpertProfile { Id = Guid.NewGuid(), UserId = user.UserId, JobTitle = "CPA", Rating = 5m };
            _expertProfiles.Add(ep);

            var slot = new ExpertSlot { Id = Guid.NewGuid(), ExpertProfileId = ep.Id };
            _expertSlots.Add(slot);

            var booking = new Booking
            {
                Id = Guid.NewGuid(),
                ExpertSlotId = slot.Id,
                SpecializationId = 1,
                Fee = 500000m,
                Status = BookingStatus.SETTLED,
                CreatedAt = now.AddDays(-1)
            };
            _bookings.Add(booking);

            // 2 bản ghi EscrowTransaction cho cùng 1 BookingId (1 bản ghi Cancelled do hết hạn link cũ + 1 bản ghi Settled)
            _escrows.AddRange(new[]
            {
                new EscrowTransaction { Id = Guid.NewGuid(), BookingId = booking.Id, Amount = 500000m, CommissionAmount = 100000m, ExpertReceivable = 400000m, EscrowStatus = EscrowStatus.Cancelled },
                new EscrowTransaction { Id = Guid.NewGuid(), BookingId = booking.Id, Amount = 500000m, CommissionAmount = 100000m, ExpertReceivable = 400000m, EscrowStatus = EscrowStatus.Settled }
            });

            var result = await _service.GetTopPerformersAsync(bypassCache: true);

            result.TopExperts.Should().HaveCount(1);
            result.TopExperts[0].CompletedBookingsInPeriod.Should().Be(1);
            result.TopExperts[0].NetRevenueInPeriod.Should().Be(400000m);
            result.TopExperts[0].PlatformCommissionGenerated.Should().Be(100000m);
        }
    }
}
