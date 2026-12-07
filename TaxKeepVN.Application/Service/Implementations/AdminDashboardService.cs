using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using TaxKeepVN.Application.DTOs.AdminDashboard;
using TaxKeepVN.Application.Exceptions;
using TaxKeepVN.Application.Service.Interfaces;
using TaxKeepVN.Domain.Entities;
using TaxKeepVN.Domain.Enums;
using TaxKeepVN.Domain.IRepositories;

namespace TaxKeepVN.Application.Service.Implementations
{
    public class AdminDashboardService : IAdminDashboardService
    {
        private const string CachePrefix = "taxkeep:admin_dashboard:";
        private const string ConfigCacheKey = "taxkeep:admin_dashboard:config";
        private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
        private static readonly string[] ValidGranularities = { "DAY", "WEEK", "MONTH" };
        private static readonly string[] ValidWidgets =
        {
            "overview",
            "action_queue",
            "revenue_trends",
            "operations",
            "top_performers"
        };

        private readonly IUnitOfWork _unitOfWork;
        private readonly IRedisCacheService? _redisCache;

        public AdminDashboardService(IUnitOfWork unitOfWork, IRedisCacheService? redisCache = null)
        {
            _unitOfWork = unitOfWork;
            _redisCache = redisCache;
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  1. CẤU HÌNH ĐỘNG (ZERO-HARDCODE)
        // ══════════════════════════════════════════════════════════════════════════

        public async Task<AdminDashboardConfigDto> GetConfigAsync()
        {
            if (_redisCache != null)
            {
                var cached = await _redisCache.GetAsync<AdminDashboardConfigDto>(ConfigCacheKey);
                if (cached != null) return cached;
            }

            var repo = _unitOfWork.Repository<AdminDashboardConfiguration>();
            var all = await repo.GetAllAsync();
            var entity = all.OrderBy(c => c.Id).FirstOrDefault();

            var dto = entity == null ? new AdminDashboardConfigDto() : MapConfigToDto(entity);

            if (_redisCache != null)
            {
                await _redisCache.SetAsync(ConfigCacheKey, dto, TimeSpan.FromHours(24));
            }

            return dto;
        }

        public async Task<AdminDashboardConfigDto> UpdateConfigAsync(AdminDashboardConfigDto request)
        {
            if (request == null)
                throw new BadRequestException("INVALID_CONFIG", "Dữ liệu cấu hình không được để trống.");

            if (request.DefaultDateRangeDays > request.MaxDateRangeDays)
                throw new BadRequestException("INVALID_CONFIG",
                    "DefaultDateRangeDays không được lớn hơn MaxDateRangeDays.");

            var normalizedGranularity = (request.DefaultTrendGranularity ?? "DAY").Trim().ToUpperInvariant();
            if (!ValidGranularities.Contains(normalizedGranularity))
                throw new BadRequestException("INVALID_GRANULARITY",
                    "DefaultTrendGranularity chỉ chấp nhận: DAY, WEEK, MONTH.");

            var sanitizedWidgets = (request.EnabledWidgets ?? new List<string>())
                .Where(w => !string.IsNullOrWhiteSpace(w))
                .Select(w => w.Trim().ToLowerInvariant())
                .Where(w => ValidWidgets.Contains(w))
                .Distinct()
                .ToList();

            if (sanitizedWidgets.Count == 0)
            {
                sanitizedWidgets = ValidWidgets.ToList();
            }

            request.DefaultTrendGranularity = normalizedGranularity;
            request.EnabledWidgets = sanitizedWidgets;

            var repo = _unitOfWork.Repository<AdminDashboardConfiguration>();
            var all = await repo.GetAllAsync();
            var entity = all.OrderBy(c => c.Id).FirstOrDefault();

            if (entity == null)
            {
                entity = new AdminDashboardConfiguration { Id = 1 };
                ApplyConfigFromDto(request, entity);
                entity.UpdatedAt = DateTimeOffset.UtcNow;
                await repo.AddAsync(entity);
            }
            else
            {
                ApplyConfigFromDto(request, entity);
                entity.UpdatedAt = DateTimeOffset.UtcNow;
                repo.Update(entity);
            }

            await _unitOfWork.SaveChangesAsync();

            if (_redisCache != null)
            {
                await _redisCache.RemoveByPrefixAsync(CachePrefix);
            }

            return MapConfigToDto(entity);
        }

        public async Task<AdminDashboardConfigDto> ResetConfigToDefaultsAsync()
        {
            return await UpdateConfigAsync(new AdminDashboardConfigDto());
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  2. KHỐI A — OVERVIEW (KPI TỔNG HỢP & TĂNG TRƯỞNG KỲ TRƯỚC)
        // ══════════════════════════════════════════════════════════════════════════

        public async Task<AdminDashboardOverviewDto> GetOverviewAsync(
            DateTimeOffset? fromDate = null,
            DateTimeOffset? toDate = null,
            bool comparePrevious = true,
            bool bypassCache = false)
        {
            var config = await GetConfigAsync();
            var (from, to) = ResolveAndValidateDateRange(fromDate, toDate, config);

            var cacheKey = $"{CachePrefix}data:overview:{from.UtcDateTime:yyyyMMddHH}:{to.UtcDateTime:yyyyMMddHH}:{comparePrevious}";
            if (!bypassCache && config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                var cached = await _redisCache.GetAsync<AdminDashboardOverviewDto>(cacheKey);
                if (cached != null) return cached;
            }

            var span = to - from;
            DateTimeOffset? prevFrom = comparePrevious ? from - span : null;
            DateTimeOffset? prevTo = comparePrevious ? from : null;

            // 1. Users & Experts
            var allUsers = (await _unitOfWork.Repository<User>().GetAllAsync()).ToList();
            var allExperts = (await _unitOfWork.Repository<ExpertProfile>().GetAllAsync()).ToList();

            var newUsersInPeriod = allUsers.Count(u => u.CreatedAt >= from && u.CreatedAt <= to);
            int? prevNewUsers = comparePrevious
                ? allUsers.Count(u => u.CreatedAt >= prevFrom!.Value && u.CreatedAt < prevTo!.Value)
                : null;

            var usersByRole = allUsers
                .GroupBy(u => string.IsNullOrWhiteSpace(u.UserRole) ? "unknown" : u.UserRole.Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.Count());

            var userKpi = new UserKpiSummaryDto
            {
                TotalUsers = allUsers.Count,
                NewUsersInPeriod = newUsersInPeriod,
                NewUsersGrowthPercent = comparePrevious ? CalcGrowthPercent(newUsersInPeriod, prevNewUsers!.Value) : null,
                VerifiedEmailUsers = allUsers.Count(u => u.IsEmailVerified),
                ActiveExperts = allExperts.Count(e => e.IsActive),
                UsersByRole = usersByRole
            };

            // 2. Subscriptions & Escrow Revenue
            var allSubs = (await _unitOfWork.Repository<UserSubscription>().GetAllAsync()).ToList();
            var allEscrows = (await _unitOfWork.Repository<EscrowTransaction>().GetAllAsync()).ToList();

            var paidSubsInPeriod = allSubs.Where(s => IsPaidSubscription(s) && s.CreatedAt >= from && s.CreatedAt <= to).ToList();
            var subRevenue = paidSubsInPeriod.Sum(s => s.AmountPaid);

            var settledOrPaidEscrowsInPeriod = allEscrows.Where(e =>
                IsRevenueGeneratingEscrow(e) &&
                (e.PaidAt ?? e.CreatedAt) >= from && (e.PaidAt ?? e.CreatedAt) <= to).ToList();

            var commissionRevenue = settledOrPaidEscrowsInPeriod.Sum(GetEffectivePlatformCommission);
            var consultationGmv = settledOrPaidEscrowsInPeriod.Sum(e => e.Amount);
            var totalPlatformRevenue = subRevenue + commissionRevenue;

            decimal? prevSubRevenue = null;
            decimal? prevTotalPlatformRevenue = null;
            if (comparePrevious)
            {
                prevSubRevenue = allSubs
                    .Where(s => IsPaidSubscription(s) && s.CreatedAt >= prevFrom!.Value && s.CreatedAt < prevTo!.Value)
                    .Sum(s => s.AmountPaid);
                var prevCommission = allEscrows
                    .Where(e =>
                        IsRevenueGeneratingEscrow(e) &&
                        (e.PaidAt ?? e.CreatedAt) >= prevFrom!.Value && (e.PaidAt ?? e.CreatedAt) < prevTo!.Value)
                    .Sum(GetEffectivePlatformCommission);
                prevTotalPlatformRevenue = prevSubRevenue.Value + prevCommission;
            }

            var currentEscrowHeld = allEscrows
                .Where(e => e.EscrowStatus == EscrowStatus.HeldInEscrow ||
                            e.EscrowStatus == EscrowStatus.CoolingDown ||
                            e.EscrowStatus == EscrowStatus.Disputed)
                .Sum(e => e.Amount);

            var escrowRefundedInPeriod = allEscrows
                .Where(e => (e.EscrowStatus == EscrowStatus.Refunded || e.EscrowStatus == EscrowStatus.PartiallyRefunded) &&
                            e.RefundAmount > 0 &&
                            (e.RefundedAt ?? e.UpdatedAt) >= from && (e.RefundedAt ?? e.UpdatedAt) <= to)
                .Sum(e => e.RefundAmount);

            var subRefundTxs = (await _unitOfWork.Repository<WalletTransaction>()
                .FindAsync(t => t.TransactionType == "SUBSCRIPTION_REFUND" && t.Amount > 0 && t.CreatedAt >= from && t.CreatedAt <= to))
                .ToList();
            var refundedSubIdsWithTx = subRefundTxs
                .Where(t => t.ReferenceId.HasValue)
                .Select(t => t.ReferenceId!.Value)
                .ToHashSet();
            var subRefundFromTx = subRefundTxs.Sum(t => t.Amount);
            var subRefundFallback = allSubs
                .Where(s => IsRefundedSubscription(s) && !refundedSubIdsWithTx.Contains(s.Id) && s.UpdatedAt >= from && s.UpdatedAt <= to)
                .Sum(s => s.AmountPaid);

            var refundedInPeriod = escrowRefundedInPeriod + subRefundFromTx + subRefundFallback;

            var revenueKpi = new RevenueKpiSummaryDto
            {
                TotalPlatformRevenue = totalPlatformRevenue,
                TotalPlatformRevenueGrowthPercent = comparePrevious ? CalcGrowthPercent(totalPlatformRevenue, prevTotalPlatformRevenue!.Value) : null,
                SubscriptionRevenue = subRevenue,
                SubscriptionRevenueGrowthPercent = comparePrevious ? CalcGrowthPercent(subRevenue, prevSubRevenue!.Value) : null,
                PlatformCommissionRevenue = commissionRevenue,
                ConsultationGmv = consultationGmv,
                CurrentEscrowHeldAmount = currentEscrowHeld,
                TotalRefundedAmount = refundedInPeriod
            };

            // 3. Consultations & Reviews
            var allBookings = (await _unitOfWork.Repository<Booking>().GetAllAsync()).ToList();
            var bookingsInPeriod = allBookings.Where(b => b.CreatedAt >= from && b.CreatedAt <= to).ToList();
            int? prevBookingsCount = comparePrevious
                ? allBookings.Count(b => b.CreatedAt >= prevFrom!.Value && b.CreatedAt < prevTo!.Value)
                : null;

            var completedCount = bookingsInPeriod.Count(b => b.Status == BookingStatus.COMPLETED || b.Status == BookingStatus.SETTLED);
            var cancelledCount = bookingsInPeriod.Count(b =>
                b.Status == BookingStatus.CANCELLED_BY_USER ||
                b.Status == BookingStatus.CANCELLED_BY_EXPERT ||
                b.Status == BookingStatus.EXPIRED_UNPAID ||
                b.Status == BookingStatus.EXPIRED_NO_RESPONSE ||
                b.Status == BookingStatus.REJECTED_BY_EXPERT);
            var disputeCount = bookingsInPeriod.Count(b => b.Status == BookingStatus.UNDER_DISPUTE);

            var publishedReviews = (await _unitOfWork.Repository<ExpertReview>()
                .FindAsync(r => r.IsPublished)).ToList();

            var consultationKpi = new ConsultationKpiSummaryDto
            {
                TotalBookingsInPeriod = bookingsInPeriod.Count,
                BookingsGrowthPercent = comparePrevious ? CalcGrowthPercent(bookingsInPeriod.Count, prevBookingsCount!.Value) : null,
                CompletedBookings = completedCount,
                CancelledOrExpiredBookings = cancelledCount,
                UnderDisputeBookings = disputeCount,
                CompletionRatePercent = bookingsInPeriod.Count > 0
                    ? Math.Round((decimal)completedCount * 100m / bookingsInPeriod.Count, 2)
                    : 0m,
                AverageExpertRating = publishedReviews.Count > 0
                    ? Math.Round((decimal)publishedReviews.Average(r => r.Rating), 2)
                    : 0m,
                TotalPublishedReviews = publishedReviews.Count
            };

            // 4. Tax Operations & AI Quota
            var fromUtc = from.UtcDateTime;
            var toUtc = to.UtcDateTime;

            var lockedDossiers = (await _unitOfWork.Repository<TaxSettlementDossier>()
                .FindAsync(d => d.Status == "LOCKED")).ToList();
            var lockedInPeriod = lockedDossiers
                .Where(d => (d.LockedAt ?? d.CreatedAt) >= fromUtc && (d.LockedAt ?? d.CreatedAt) <= toUtc)
                .ToList();

            var docsInPeriod = (await _unitOfWork.Repository<Document>()
                .FindAsync(d => d.CreatedAt >= fromUtc && d.CreatedAt <= toUtc)).ToList();
            var docsWithThreshold = docsInPeriod.Where(d => d.IsPassedThreshold.HasValue).ToList();
            var passedDocs = docsWithThreshold.Count(d => d.IsPassedThreshold == true);

            var activeDependents = (await _unitOfWork.Repository<Dependent>()
                .FindAsync(d => !d.IsDeleted)).ToList();

            var currentMonth = DateTimeOffset.UtcNow.ToOffset(VietnamOffset).ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var currentQuotaUsages = (await _unitOfWork.Repository<SubscriptionQuotaUsage>()
                .FindAsync(q => q.PeriodMonth == currentMonth)).ToList();

            var taxOpsKpi = new TaxOperationsKpiSummaryDto
            {
                LockedSettlementDossiersInPeriod = lockedInPeriod.Count,
                TotalLockedSettlementDossiers = lockedDossiers.Count,
                TotalRefundAmountCalculated = lockedInPeriod.Sum(d => d.RefundAmount),
                TotalDueAmountCalculated = lockedInPeriod.Sum(d => d.DueAmount),
                OcrDocumentsInPeriod = docsInPeriod.Count,
                OcrPassRatePercent = docsWithThreshold.Count > 0
                    ? Math.Round((decimal)passedDocs * 100m / docsWithThreshold.Count, 2)
                    : 0m,
                TotalActiveDependents = activeDependents.Count,
                AiQuestionsUsedCurrentMonth = currentQuotaUsages.Sum(q => q.AiQuestionsUsed),
                OcrScansUsedCurrentMonth = currentQuotaUsages.Sum(q => q.OcrScansUsed)
            };

            var result = new AdminDashboardOverviewDto
            {
                FromDate = from,
                ToDate = to,
                PreviousFromDate = prevFrom,
                PreviousToDate = prevTo,
                GeneratedAt = DateTimeOffset.UtcNow,
                Users = userKpi,
                Revenue = revenueKpi,
                Consultations = consultationKpi,
                TaxOperations = taxOpsKpi
            };

            if (config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                await _redisCache.SetAsync(cacheKey, result, TimeSpan.FromSeconds(config.CacheTtlSeconds));
            }

            return result;
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  3. KHỐI B — ACTION QUEUE (TRUNG TÂM VIỆC CẦN ADMIN XỬ LÝ NGAY)
        // ══════════════════════════════════════════════════════════════════════════

        public async Task<AdminActionQueueDto> GetActionQueueAsync(bool bypassCache = false)
        {
            var config = await GetConfigAsync();
            var cacheKey = $"{CachePrefix}data:action_queue";

            if (!bypassCache && config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                var cached = await _redisCache.GetAsync<AdminActionQueueDto>(cacheKey);
                if (cached != null) return cached;
            }

            var now = DateTimeOffset.UtcNow;
            var expertAppSlaCutoff = now.AddHours(-config.ExpertAppSlaHours);
            var withdrawalSlaCutoff = now.AddHours(-config.PendingWithdrawalSlaHours);

            // 1. Hồ sơ chuyên gia chờ thẩm định
            var pendingApps = (await _unitOfWork.Repository<ExpertApplication>()
                .FindAsync(a => a.Status == ExpertApplicationStatus.PendingReview)).ToList();
            var overdueApps = pendingApps.Count(a => (a.SubmittedAt ?? a.CreatedAt) <= expertAppSlaCutoff);

            // 2. Khiếu nại/Tranh chấp chờ Admin phán quyết
            var awaitingAdminDisputes = (await _unitOfWork.Repository<BookingDispute>()
                .FindAsync(d => d.Status == "AWAITING_ADMIN_RESOLUTION")).ToList();
            var waitingExpertDisputes = (await _unitOfWork.Repository<BookingDispute>()
                .FindAsync(d => d.Status == "PENDING_EXPERT_RESPONSE")).ToList();
            var overdueExpertDisputes = waitingExpertDisputes.Count(d => d.ExpertResponseDeadline.HasValue && d.ExpertResponseDeadline.Value <= now);

            // 3. Yêu cầu rút tiền chờ duyệt
            var pendingWithdrawals = (await _unitOfWork.Repository<WithdrawalRequest>()
                .FindAsync(w => w.Status == "PENDING")).ToList();
            var overdueWithdrawals = pendingWithdrawals.Count(w => w.CreatedAt <= withdrawalSlaCutoff);
            var highValueWithdrawals = pendingWithdrawals.Count(w => w.Amount >= config.HighValueWithdrawalAlertVnd);
            var totalPendingWithdrawalVnd = pendingWithdrawals.Sum(w => w.Amount);

            // 4. Đánh giá bị gắn cờ tiêu cực
            var flaggedReviews = (await _unitOfWork.Repository<ExpertReview>()
                .FindAsync(r => r.IsFlaggedForReview && r.IsPublished)).ToList();

            // 5. Nhóm NPT mới do AI đề xuất chờ kích hoạt
            var pendingAiGroups = (await _unitOfWork.Repository<DependentGroupCatalog>()
                .FindAsync(g => !g.IsActive && g.Source == "AI")).ToList();

            // 6. Chứng chỉ chuyên gia đang chờ thẩm định (chỉ đếm chứng chỉ thuộc hồ sơ đang PendingReview)
            var pendingAppIds = pendingApps.Select(a => a.Id).ToHashSet();
            var pendingCerts = pendingAppIds.Count == 0
                ? new List<ExpertApplicationCertificate>()
                : (await _unitOfWork.Repository<ExpertApplicationCertificate>()
                    .FindAsync(c => c.VerificationStatus == CertificateVerificationStatus.PendingVerification))
                    .Where(c => pendingAppIds.Contains(c.ApplicationId))
                    .ToList();

            var items = new List<ActionQueueItemDto>
            {
                new()
                {
                    Key = "PENDING_EXPERT_APPLICATIONS",
                    Label = "Hồ sơ đăng ký chuyên gia chờ duyệt",
                    PendingCount = pendingApps.Count,
                    OverdueSlaCount = overdueApps,
                    WarningThreshold = config.PendingExpertAppWarningThreshold,
                    Severity = EvaluateSeverity(pendingApps.Count, overdueApps, config.PendingExpertAppWarningThreshold),
                    ActionPath = "/admin/expert-applications?status=PendingReview",
                    Note = overdueApps > 0 ? $"{overdueApps} hồ sơ quá hạn SLA ({config.ExpertAppSlaHours}h)." : null
                },
                new()
                {
                    Key = "OPEN_DISPUTES",
                    Label = "Khiếu nại / Tranh chấp chờ phán quyết",
                    PendingCount = awaitingAdminDisputes.Count,
                    OverdueSlaCount = overdueExpertDisputes,
                    WarningThreshold = config.OpenDisputeWarningThreshold,
                    Severity = EvaluateSeverity(awaitingAdminDisputes.Count, overdueExpertDisputes, config.OpenDisputeWarningThreshold),
                    ActionPath = "/admin/disputes?status=AWAITING_ADMIN_RESOLUTION",
                    Note = waitingExpertDisputes.Count > 0 ? $"Ngoài ra còn {waitingExpertDisputes.Count} vụ đang chờ chuyên gia giải trình." : null
                },
                new()
                {
                    Key = "PENDING_WITHDRAWALS",
                    Label = "Yêu cầu rút tiền chờ xử lý",
                    PendingCount = pendingWithdrawals.Count,
                    OverdueSlaCount = overdueWithdrawals,
                    WarningThreshold = config.PendingWithdrawalWarningThreshold,
                    Severity = EvaluateSeverity(pendingWithdrawals.Count, overdueWithdrawals + highValueWithdrawals, config.PendingWithdrawalWarningThreshold),
                    TotalAmountVnd = totalPendingWithdrawalVnd,
                    HighValueCount = highValueWithdrawals,
                    ActionPath = "/admin/withdrawals?status=PENDING",
                    Note = highValueWithdrawals > 0
                        ? $"{highValueWithdrawals} lệnh giá trị lớn (>= {config.HighValueWithdrawalAlertVnd:N0} VNĐ)."
                        : null
                },
                new()
                {
                    Key = "FLAGGED_REVIEWS",
                    Label = "Đánh giá tiêu cực cần kiểm duyệt",
                    PendingCount = flaggedReviews.Count,
                    OverdueSlaCount = 0,
                    WarningThreshold = config.FlaggedReviewWarningThreshold,
                    Severity = EvaluateSeverity(flaggedReviews.Count, 0, config.FlaggedReviewWarningThreshold),
                    ActionPath = "/admin/reviews/flagged"
                },
                new()
                {
                    Key = "PENDING_AI_DEPENDENT_GROUPS",
                    Label = "Nhóm người phụ thuộc AI đề xuất chưa bật",
                    PendingCount = pendingAiGroups.Count,
                    OverdueSlaCount = 0,
                    WarningThreshold = config.PendingAiGroupWarningThreshold,
                    Severity = EvaluateSeverity(pendingAiGroups.Count, 0, config.PendingAiGroupWarningThreshold),
                    ActionPath = "/admin/dependent-groups?isActive=false"
                },
                new()
                {
                    Key = "PENDING_EXPERT_CERTIFICATES",
                    Label = "Chứng chỉ chuyên gia chờ xác minh",
                    PendingCount = pendingCerts.Count,
                    OverdueSlaCount = 0,
                    WarningThreshold = config.PendingExpertAppWarningThreshold,
                    Severity = EvaluateSeverity(pendingCerts.Count, 0, config.PendingExpertAppWarningThreshold),
                    ActionPath = "/admin/expert-applications"
                }
            };

            var overallSeverity = items.Any(i => i.Severity == "CRITICAL")
                ? "CRITICAL"
                : items.Any(i => i.Severity == "WARNING")
                    ? "WARNING"
                    : "NORMAL";

            var result = new AdminActionQueueDto
            {
                GeneratedAt = now,
                TotalPendingItems = items.Sum(i => i.PendingCount),
                OverallSeverity = overallSeverity,
                Items = items
            };

            if (config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                await _redisCache.SetAsync(cacheKey, result, TimeSpan.FromSeconds(config.CacheTtlSeconds));
            }

            return result;
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  4. KHỐI C — REVENUE TRENDS & FINANCIALS
        // ══════════════════════════════════════════════════════════════════════════

        public async Task<AdminRevenueTrendsDto> GetRevenueTrendsAsync(
            DateTimeOffset? fromDate = null,
            DateTimeOffset? toDate = null,
            string? granularity = null,
            bool bypassCache = false)
        {
            var config = await GetConfigAsync();
            var (from, to) = ResolveAndValidateDateRange(fromDate, toDate, config);

            var resolvedGranularity = string.IsNullOrWhiteSpace(granularity)
                ? config.DefaultTrendGranularity
                : granularity.Trim().ToUpperInvariant();

            if (!ValidGranularities.Contains(resolvedGranularity))
                throw new BadRequestException("INVALID_GRANULARITY",
                    "granularity chỉ chấp nhận: DAY, WEEK, MONTH.");

            var cacheKey = $"{CachePrefix}data:revenue_trends:{from.UtcDateTime:yyyyMMddHH}:{to.UtcDateTime:yyyyMMddHH}:{resolvedGranularity}";
            if (!bypassCache && config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                var cached = await _redisCache.GetAsync<AdminRevenueTrendsDto>(cacheKey);
                if (cached != null) return cached;
            }

            var allPlans = (await _unitOfWork.Repository<SubscriptionPlan>().GetAllAsync()).ToList();
            var allSubs = (await _unitOfWork.Repository<UserSubscription>().GetAllAsync()).ToList();
            var allEscrows = (await _unitOfWork.Repository<EscrowTransaction>().GetAllAsync()).ToList();
            var allWallets = (await _unitOfWork.Repository<UserWallet>().GetAllAsync()).ToList();
            var allWithdrawals = (await _unitOfWork.Repository<WithdrawalRequest>().GetAllAsync()).ToList();

            var paidSubsInPeriod = allSubs
                .Where(s => IsPaidSubscription(s) && s.CreatedAt >= from && s.CreatedAt <= to)
                .ToList();

            var activeEscrowsInPeriod = allEscrows
                .Where(e =>
                    IsRevenueGeneratingEscrow(e) &&
                    (e.PaidAt ?? e.CreatedAt) >= from && (e.PaidAt ?? e.CreatedAt) <= to)
                .ToList();

            var refundedEscrowsInPeriod = allEscrows
                .Where(e => (e.EscrowStatus == EscrowStatus.Refunded || e.EscrowStatus == EscrowStatus.PartiallyRefunded) &&
                            e.RefundAmount > 0 &&
                            (e.RefundedAt ?? e.UpdatedAt) >= from && (e.RefundedAt ?? e.UpdatedAt) <= to)
                .ToList();

            var subRefundTxsInPeriod = (await _unitOfWork.Repository<WalletTransaction>()
                .FindAsync(t => t.TransactionType == "SUBSCRIPTION_REFUND" && t.Amount > 0 && t.CreatedAt >= from && t.CreatedAt <= to))
                .ToList();
            var refundedSubIdsWithTx = subRefundTxsInPeriod
                .Where(t => t.ReferenceId.HasValue)
                .Select(t => t.ReferenceId!.Value)
                .ToHashSet();
            var refundedSubsFallbackInPeriod = allSubs
                .Where(s => IsRefundedSubscription(s) && !refundedSubIdsWithTx.Contains(s.Id) && s.UpdatedAt >= from && s.UpdatedAt <= to)
                .ToList();

            // Build time-series buckets
            var buckets = new SortedDictionary<string, RevenueTrendPointDto>(StringComparer.Ordinal);
            RevenueTrendPointDto GetOrCreateBucket(string label)
            {
                if (!buckets.TryGetValue(label, out var point))
                {
                    point = new RevenueTrendPointDto { PeriodLabel = label };
                    buckets[label] = point;
                }
                return point;
            }

            foreach (var sub in paidSubsInPeriod)
            {
                var label = FormatBucketLabel(sub.CreatedAt, resolvedGranularity);
                var pt = GetOrCreateBucket(label);
                pt.SubscriptionRevenue += sub.AmountPaid;
                pt.PaidSubscriptionCount += 1;
            }

            foreach (var esc in activeEscrowsInPeriod)
            {
                var label = FormatBucketLabel(esc.PaidAt ?? esc.CreatedAt, resolvedGranularity);
                var pt = GetOrCreateBucket(label);
                pt.PlatformCommissionRevenue += GetEffectivePlatformCommission(esc);
                pt.ConsultationGmv += esc.Amount;
                pt.BookingCount += 1;
            }

            foreach (var refEsc in refundedEscrowsInPeriod)
            {
                var label = FormatBucketLabel(refEsc.RefundedAt ?? refEsc.UpdatedAt, resolvedGranularity);
                var pt = GetOrCreateBucket(label);
                pt.RefundedAmount += refEsc.RefundAmount;
            }

            foreach (var refTx in subRefundTxsInPeriod)
            {
                var label = FormatBucketLabel(refTx.CreatedAt, resolvedGranularity);
                var pt = GetOrCreateBucket(label);
                pt.RefundedAmount += refTx.Amount;
            }

            foreach (var refSub in refundedSubsFallbackInPeriod)
            {
                var label = FormatBucketLabel(refSub.UpdatedAt, resolvedGranularity);
                var pt = GetOrCreateBucket(label);
                pt.RefundedAmount += refSub.AmountPaid;
            }

            foreach (var pt in buckets.Values)
            {
                pt.TotalPlatformRevenue = pt.SubscriptionRevenue + pt.PlatformCommissionRevenue;
            }

            // Breakdown by Plan (respect TopPlansLimit from config)
            var planBreakdown = allPlans
                .Select(p =>
                {
                    var activeCount = allSubs.Count(s => s.PlanId == p.Id && string.Equals(s.Status, "active", StringComparison.OrdinalIgnoreCase));
                    var paidInPeriod = paidSubsInPeriod.Where(s => s.PlanId == p.Id).ToList();
                    return new PlanRevenueBreakdownDto
                    {
                        PlanId = p.Id,
                        PlanName = p.Name,
                        Slug = p.Slug,
                        ActiveSubscribers = activeCount,
                        PaidOrdersInPeriod = paidInPeriod.Count,
                        RevenueInPeriod = paidInPeriod.Sum(s => s.AmountPaid)
                    };
                })
                .OrderByDescending(p => p.RevenueInPeriod)
                .ThenByDescending(p => p.ActiveSubscribers)
                .Take(config.TopPlansLimit)
                .ToList();

            var byBillingCycle = paidSubsInPeriod
                .GroupBy(s => string.IsNullOrWhiteSpace(s.BillingCycle) ? "other" : s.BillingCycle.Trim().ToLowerInvariant())
                .ToDictionary(g => g.Key, g => g.Sum(x => x.AmountPaid));

            var pendingWithdrawals = allWithdrawals.Where(w => w.Status == "PENDING").ToList();
            var completedWithdrawalsInPeriod = allWithdrawals
                .Where(w => w.Status == "COMPLETED" && (w.ProcessedAt ?? w.UpdatedAt) >= from && (w.ProcessedAt ?? w.UpdatedAt) <= to)
                .Sum(w => w.Amount);

            var result = new AdminRevenueTrendsDto
            {
                FromDate = from,
                ToDate = to,
                Granularity = resolvedGranularity,
                GeneratedAt = DateTimeOffset.UtcNow,
                TimeSeries = buckets.Values.ToList(),
                SubscriptionByPlan = planBreakdown,
                SubscriptionByBillingCycle = byBillingCycle,
                WalletCashflow = new WalletCashflowSummaryDto
                {
                    TotalAvailableBalance = allWallets.Sum(w => w.AvailableBalance),
                    TotalFrozenBalance = allWallets.Sum(w => w.FrozenBalance),
                    TotalExpertEarnedAllTime = allWallets
                        .Where(w => string.Equals(w.WalletType, "EXPERT", StringComparison.OrdinalIgnoreCase))
                        .Sum(w => w.TotalEarned),
                    TotalWithdrawnCompletedInPeriod = completedWithdrawalsInPeriod,
                    PendingWithdrawalAmount = pendingWithdrawals.Sum(w => w.Amount),
                    PendingWithdrawalCount = pendingWithdrawals.Count
                }
            };

            if (config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                await _redisCache.SetAsync(cacheKey, result, TimeSpan.FromSeconds(config.CacheTtlSeconds));
            }

            return result;
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  5. KHỐI D — OPERATIONS (QUYẾT TOÁN THUẾ, OCR, NPT & AI QUOTA)
        // ══════════════════════════════════════════════════════════════════════════

        public async Task<AdminOperationsMetricsDto> GetOperationsMetricsAsync(
            int? taxYear = null,
            DateTimeOffset? fromDate = null,
            DateTimeOffset? toDate = null,
            bool bypassCache = false)
        {
            var config = await GetConfigAsync();
            var (from, to) = ResolveAndValidateDateRange(fromDate, toDate, config);
            var targetYear = taxYear ?? DateTimeOffset.UtcNow.ToOffset(VietnamOffset).Year;

            var cacheKey = $"{CachePrefix}data:operations:{targetYear}:{from.UtcDateTime:yyyyMMddHH}:{to.UtcDateTime:yyyyMMddHH}";
            if (!bypassCache && config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                var cached = await _redisCache.GetAsync<AdminOperationsMetricsDto>(cacheKey);
                if (cached != null) return cached;
            }

            // 1. Tax Periods & Settlement Dossiers for targetYear
            var periods = (await _unitOfWork.Repository<TaxPeriod>()
                .FindAsync(p => p.TaxYear == (short)targetYear)).ToList();
            var dossiers = (await _unitOfWork.Repository<TaxSettlementDossier>()
                .FindAsync(d => d.TaxYear == targetYear)).ToList();

            var lockedDossiers = dossiers.Where(d => string.Equals(d.Status, "LOCKED", StringComparison.OrdinalIgnoreCase)).ToList();
            var funnel = new SettlementFunnelDto
            {
                DraftTaxPeriods = periods.Count(p => string.Equals(p.Status?.Trim(), "DRAFT", StringComparison.OrdinalIgnoreCase)),
                SubmittedTaxPeriods = periods.Count(p => string.Equals(p.Status?.Trim(), "SUBMITTED", StringComparison.OrdinalIgnoreCase)),
                DraftDossiers = dossiers.Count(d => string.Equals(d.Status, "DRAFT", StringComparison.OrdinalIgnoreCase)),
                LockedDossiers = lockedDossiers.Count,
                ExportedZipDossiers = lockedDossiers.Count(d => !string.IsNullOrWhiteSpace(d.ZipFileUrl)),
                TotalTaxPayable = lockedDossiers.Sum(d => d.TaxPayable),
                TotalRefundAmount = lockedDossiers.Sum(d => d.RefundAmount),
                TotalDueAmount = lockedDossiers.Sum(d => d.DueAmount)
            };

            // 2. OCR Health
            var fromUtc = from.UtcDateTime;
            var toUtc = to.UtcDateTime;
            var docs = (await _unitOfWork.Repository<Document>()
                .FindAsync(d => d.CreatedAt >= fromUtc && d.CreatedAt <= toUtc)).ToList();
            var evaluatedDocs = docs.Where(d => d.IsPassedThreshold.HasValue).ToList();
            var passedCount = evaluatedDocs.Count(d => d.IsPassedThreshold == true);
            var failedCount = evaluatedDocs.Count(d => d.IsPassedThreshold == false);
            var passRate = evaluatedDocs.Count > 0 ? Math.Round((decimal)passedCount * 100m / evaluatedDocs.Count, 2) : 0m;
            var lowConfRate = evaluatedDocs.Count > 0 ? Math.Round((decimal)failedCount * 100m / evaluatedDocs.Count, 2) : 0m;
            var docsWithConf = docs.Where(d => d.OverallConfidence.HasValue).ToList();

            var ocrHealth = new OcrHealthMetricsDto
            {
                TotalDocumentsInPeriod = docs.Count,
                PassedThresholdCount = passedCount,
                FailedThresholdCount = failedCount,
                PassRatePercent = passRate,
                LowConfidenceRatePercent = lowConfRate,
                AverageConfidence = docsWithConf.Count > 0
                    ? Math.Round(docsWithConf.Average(d => d.OverallConfidence!.Value), 4)
                    : 0m,
                IsLowConfidenceWarning = evaluatedDocs.Count > 0 && lowConfRate >= config.LowOcrConfidenceWarningRatePercent,
                ByDocType = docs
                    .GroupBy(d => string.IsNullOrWhiteSpace(d.DocTypeCode) ? "UNKNOWN" : d.DocTypeCode!)
                    .ToDictionary(g => g.Key, g => g.Count()),
                ByStatus = docs
                    .GroupBy(d => string.IsNullOrWhiteSpace(d.Status) ? "UNKNOWN" : d.Status)
                    .ToDictionary(g => g.Key, g => g.Count())
            };

            // 3. Dependents
            var activeDeps = (await _unitOfWork.Repository<Dependent>()
                .FindAsync(d => !d.IsDeleted)).ToList();
            var pendingAiGroupsCount = (await _unitOfWork.Repository<DependentGroupCatalog>()
                .FindAsync(g => !g.IsActive && g.Source == "AI")).Count();
            var completeCount = activeDeps.Count(d => d.IsProfileComplete);

            var depMetrics = new DependentMetricsDto
            {
                TotalActiveDependents = activeDeps.Count,
                ProfileCompleteCount = completeCount,
                ProfileIncompleteCount = activeDeps.Count - completeCount,
                ProfileCompletionRatePercent = activeDeps.Count > 0
                    ? Math.Round((decimal)completeCount * 100m / activeDeps.Count, 2)
                    : 0m,
                PendingAiSuggestedGroups = pendingAiGroupsCount,
                ByGroup = activeDeps
                    .GroupBy(d => string.IsNullOrWhiteSpace(d.CurrentGroup) ? "UNKNOWN" : d.CurrentGroup)
                    .ToDictionary(g => g.Key, g => g.Count()),
                ByRelationship = activeDeps
                    .GroupBy(d => string.IsNullOrWhiteSpace(d.Relationship) ? "UNKNOWN" : d.Relationship)
                    .ToDictionary(g => g.Key, g => g.Count())
            };

            // 4. AI & OCR Quota Usage for current month
            var currentMonth = DateTimeOffset.UtcNow.ToOffset(VietnamOffset).ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var quotaUsages = (await _unitOfWork.Repository<SubscriptionQuotaUsage>()
                .FindAsync(q => q.PeriodMonth == currentMonth)).ToList();
            var activeSubs = (await _unitOfWork.Repository<UserSubscription>()
                .FindAsync(s => s.Status == "active")).ToList();
            var activeSubByUser = activeSubs
                .GroupBy(s => s.UserId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First());

            int nearAiLimit = 0;
            int nearOcrLimit = 0;
            foreach (var usage in quotaUsages)
            {
                if (!activeSubByUser.TryGetValue(usage.UserId, out var sub)) continue;

                if (sub.SnapshotMaxAiQuestionsPerMonth > 0 &&
                    usage.AiQuestionsUsed * 100 >= sub.SnapshotMaxAiQuestionsPerMonth * config.QuotaNearLimitPercent)
                {
                    nearAiLimit++;
                }

                if (sub.SnapshotMaxOcrScansPerMonth > 0 &&
                    usage.OcrScansUsed * 100 >= sub.SnapshotMaxOcrScansPerMonth * config.QuotaNearLimitPercent)
                {
                    nearOcrLimit++;
                }
            }

            var result = new AdminOperationsMetricsDto
            {
                TaxYear = targetYear,
                FromDate = from,
                ToDate = to,
                GeneratedAt = DateTimeOffset.UtcNow,
                SettlementFunnel = funnel,
                OcrHealth = ocrHealth,
                Dependents = depMetrics,
                AiQuota = new AiQuotaMetricsDto
                {
                    CurrentPeriodMonth = currentMonth,
                    TotalAiQuestionsUsed = quotaUsages.Sum(q => q.AiQuestionsUsed),
                    TotalOcrScansUsed = quotaUsages.Sum(q => q.OcrScansUsed),
                    ActiveUsersUsingQuota = quotaUsages.Count,
                    UsersNearAiLimitCount = nearAiLimit,
                    UsersNearOcrLimitCount = nearOcrLimit,
                    QuotaNearLimitPercentThreshold = config.QuotaNearLimitPercent
                }
            };

            if (config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                await _redisCache.SetAsync(cacheKey, result, TimeSpan.FromSeconds(config.CacheTtlSeconds));
            }

            return result;
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  6. KHỐI E — TOP PERFORMERS & RECENT ACTIVITY FEED
        // ══════════════════════════════════════════════════════════════════════════

        public async Task<AdminTopPerformersDto> GetTopPerformersAsync(
            DateTimeOffset? fromDate = null,
            DateTimeOffset? toDate = null,
            bool bypassCache = false)
        {
            var config = await GetConfigAsync();
            var (from, to) = ResolveAndValidateDateRange(fromDate, toDate, config);

            var cacheKey = $"{CachePrefix}data:top_performers:{from.UtcDateTime:yyyyMMddHH}:{to.UtcDateTime:yyyyMMddHH}";
            if (!bypassCache && config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                var cached = await _redisCache.GetAsync<AdminTopPerformersDto>(cacheKey);
                if (cached != null) return cached;
            }

            var users = (await _unitOfWork.Repository<User>().GetAllAsync()).ToDictionary(u => u.UserId);
            var expertProfiles = (await _unitOfWork.Repository<ExpertProfile>().GetAllAsync()).ToList();
            var expertSlots = (await _unitOfWork.Repository<ExpertSlot>().GetAllAsync()).ToDictionary(s => s.Id, s => s.ExpertProfileId);
            var specializations = (await _unitOfWork.Repository<Specialization>().GetAllAsync()).ToDictionary(s => s.Id);
            var bookingsInPeriod = (await _unitOfWork.Repository<Booking>()
                .FindAsync(b => b.CreatedAt >= from && b.CreatedAt <= to)).ToList();
            var escrowsByBooking = (await _unitOfWork.Repository<EscrowTransaction>().GetAllAsync())
                .GroupBy(e => e.BookingId)
                .ToDictionary(g => g.Key, g => g.ToList());

            // 1. Top Experts
            var expertStats = new Dictionary<Guid, (int completed, decimal netRev, decimal commission)>();
            foreach (var booking in bookingsInPeriod)
            {
                if (!expertSlots.TryGetValue(booking.ExpertSlotId, out var expertProfileId)) continue;
                var isCompleted = booking.Status == BookingStatus.COMPLETED || booking.Status == BookingStatus.SETTLED;

                escrowsByBooking.TryGetValue(booking.Id, out var bookingEscrows);
                var earnedEscrows = bookingEscrows?
                    .Where(IsRevenueGeneratingEscrow)
                    .ToList();
                var hasEarnedEscrow = earnedEscrows != null && earnedEscrows.Count > 0;

                if (!isCompleted && !hasEarnedEscrow) continue;

                expertStats.TryGetValue(expertProfileId, out var cur);
                expertStats[expertProfileId] = (
                    cur.completed + (isCompleted ? 1 : 0),
                    cur.netRev + (hasEarnedEscrow ? earnedEscrows!.Sum(GetEffectiveExpertReceivable) : 0m),
                    cur.commission + (hasEarnedEscrow ? earnedEscrows!.Sum(GetEffectivePlatformCommission) : 0m)
                );
            }

            var topExperts = expertProfiles
                .Select(ep =>
                {
                    expertStats.TryGetValue(ep.Id, out var st);
                    users.TryGetValue(ep.UserId, out var u);
                    return new TopExpertPerformanceDto
                    {
                        ExpertProfileId = ep.Id,
                        UserId = ep.UserId,
                        FullName = u?.FullName ?? "Chuyên gia",
                        JobTitle = ep.JobTitle,
                        Rating = ep.Rating,
                        TotalReviews = ep.TotalReviews,
                        CompletedBookingsInPeriod = st.completed,
                        NetRevenueInPeriod = st.netRev,
                        PlatformCommissionGenerated = st.commission
                    };
                })
                .OrderByDescending(e => e.NetRevenueInPeriod)
                .ThenByDescending(e => e.CompletedBookingsInPeriod)
                .ThenByDescending(e => e.Rating)
                .Take(config.TopExpertsLimit)
                .ToList();

            // 2. Top Specializations
            var topSpecs = bookingsInPeriod
                .GroupBy(b => b.SpecializationId)
                .Select(g =>
                {
                    specializations.TryGetValue(g.Key, out var spec);
                    return new TopSpecializationMetricsDto
                    {
                        SpecializationId = g.Key,
                        Code = spec?.Code ?? $"SPEC_{g.Key}",
                        Name = spec?.Name ?? "Chuyên môn khác",
                        BookingCountInPeriod = g.Count(),
                        TotalFeeInPeriod = g.Sum(x => x.Fee)
                    };
                })
                .OrderByDescending(s => s.BookingCountInPeriod)
                .ThenByDescending(s => s.TotalFeeInPeriod)
                .Take(config.TopExpertsLimit)
                .ToList();

            // 3. Recent Activity Feed (gộp từ 5 nguồn sự kiện quan trọng)
            var feed = new List<RecentAdminActivityDto>();

            var recentPaidSubs = (await _unitOfWork.Repository<UserSubscription>()
                .FindAsync(s => s.CreatedAt >= from && s.CreatedAt <= to))
                .Where(IsPaidSubscription)
                .OrderByDescending(s => s.CreatedAt)
                .Take(config.RecentActivitiesLimit);

            foreach (var sub in recentPaidSubs)
            {
                users.TryGetValue(sub.UserId, out var u);
                feed.Add(new RecentAdminActivityDto
                {
                    ActivityType = "SUBSCRIPTION_PAID",
                    EntityId = sub.Id,
                    Title = "Đăng ký gói dịch vụ trả phí",
                    Description = $"{u?.FullName ?? "Người dùng"} thanh toán gói ({sub.BillingCycle})",
                    AmountVnd = sub.AmountPaid,
                    Status = sub.Status,
                    OccurredAt = sub.CreatedAt
                });
            }

            var recentWithdrawals = (await _unitOfWork.Repository<WithdrawalRequest>()
                .FindAsync(w => w.CreatedAt >= from && w.CreatedAt <= to))
                .OrderByDescending(w => w.CreatedAt)
                .Take(config.RecentActivitiesLimit);

            foreach (var w in recentWithdrawals)
            {
                users.TryGetValue(w.UserId, out var u);
                feed.Add(new RecentAdminActivityDto
                {
                    ActivityType = "WITHDRAWAL_REQUEST",
                    EntityId = w.Id,
                    Title = "Yêu cầu rút tiền",
                    Description = $"{u?.FullName ?? w.AccountName} yêu cầu rút về {w.BankName}",
                    AmountVnd = w.Amount,
                    Status = w.Status,
                    OccurredAt = w.CreatedAt
                });
            }

            var recentDisputes = (await _unitOfWork.Repository<BookingDispute>()
                .FindAsync(d => d.CreatedAt >= from && d.CreatedAt <= to))
                .OrderByDescending(d => d.CreatedAt)
                .Take(config.RecentActivitiesLimit);

            foreach (var d in recentDisputes)
            {
                feed.Add(new RecentAdminActivityDto
                {
                    ActivityType = "DISPUTE_OPENED",
                    EntityId = d.Id,
                    Title = "Khiếu nại phiên tư vấn",
                    Description = $"Lý do: {d.Reason}",
                    Status = d.Status,
                    OccurredAt = d.CreatedAt
                });
            }

            var recentApps = (await _unitOfWork.Repository<ExpertApplication>()
                .FindAsync(a => a.Status != ExpertApplicationStatus.Draft && a.CreatedAt >= from && a.CreatedAt <= to))
                .OrderByDescending(a => a.SubmittedAt ?? a.CreatedAt)
                .Take(config.RecentActivitiesLimit);

            foreach (var a in recentApps)
            {
                feed.Add(new RecentAdminActivityDto
                {
                    ActivityType = "EXPERT_APP_SUBMITTED",
                    EntityId = a.Id,
                    Title = "Hồ sơ đăng ký chuyên gia",
                    Description = $"{a.FullName} ({a.ApplicationNumber})",
                    Status = a.Status.ToString(),
                    OccurredAt = a.SubmittedAt ?? a.CreatedAt
                });
            }

            var fromUtc = from.UtcDateTime;
            var toUtc = to.UtcDateTime;
            var recentDossiers = (await _unitOfWork.Repository<TaxSettlementDossier>()
                .FindAsync(d => d.Status == "LOCKED" && d.CreatedAt >= fromUtc && d.CreatedAt <= toUtc))
                .OrderByDescending(d => d.LockedAt ?? d.CreatedAt)
                .Take(config.RecentActivitiesLimit);

            foreach (var d in recentDossiers)
            {
                users.TryGetValue(d.TaxpayerId, out var u);
                feed.Add(new RecentAdminActivityDto
                {
                    ActivityType = "SETTLEMENT_LOCKED",
                    EntityId = d.Id,
                    Title = $"Chốt quyết toán thuế năm {d.TaxYear}",
                    Description = $"{u?.FullName ?? "Người nộp thuế"} — Hoàn: {d.RefundAmount:N0} VNĐ / Nộp thêm: {d.DueAmount:N0} VNĐ",
                    AmountVnd = d.RefundAmount > 0 ? d.RefundAmount : d.DueAmount,
                    Status = d.Status,
                    OccurredAt = new DateTimeOffset(DateTime.SpecifyKind(d.LockedAt ?? d.CreatedAt, DateTimeKind.Utc))
                });
            }

            var result = new AdminTopPerformersDto
            {
                FromDate = from,
                ToDate = to,
                GeneratedAt = DateTimeOffset.UtcNow,
                TopExperts = topExperts,
                TopSpecializations = topSpecs,
                RecentActivities = feed
                    .OrderByDescending(f => f.OccurredAt)
                    .Take(config.RecentActivitiesLimit)
                    .ToList()
            };

            if (config.CacheTtlSeconds > 0 && _redisCache != null)
            {
                await _redisCache.SetAsync(cacheKey, result, TimeSpan.FromSeconds(config.CacheTtlSeconds));
            }

            return result;
        }

        // ══════════════════════════════════════════════════════════════════════════
        //  HELPERS
        // ══════════════════════════════════════════════════════════════════════════

        private static (DateTimeOffset from, DateTimeOffset to) ResolveAndValidateDateRange(
            DateTimeOffset? fromDate,
            DateTimeOffset? toDate,
            AdminDashboardConfigDto config)
        {
            var to = toDate ?? DateTimeOffset.UtcNow;
            var from = fromDate ?? to.AddDays(-config.DefaultDateRangeDays);

            if (from > to)
                throw new BadRequestException("INVALID_DATE_RANGE", "fromDate phải nhỏ hơn hoặc bằng toDate.");

            if ((to - from).TotalDays > config.MaxDateRangeDays)
                throw new BadRequestException("DATE_RANGE_EXCEEDED",
                    $"Khoảng thời gian truy vấn không được vượt quá {config.MaxDateRangeDays} ngày (theo cấu hình hệ thống).");

            return (from, to);
        }

        private static bool IsPaidSubscription(UserSubscription sub)
        {
            return sub.AmountPaid > 0m &&
                   (string.Equals(sub.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(sub.PaymentStatus, "refunded", StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsRefundedSubscription(UserSubscription sub)
        {
            return sub.AmountPaid > 0m &&
                   string.Equals(sub.PaymentStatus, "refunded", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRevenueGeneratingEscrow(EscrowTransaction e)
        {
            return e.EscrowStatus == EscrowStatus.Settled ||
                   e.EscrowStatus == EscrowStatus.HeldInEscrow ||
                   e.EscrowStatus == EscrowStatus.CoolingDown ||
                   e.EscrowStatus == EscrowStatus.PartiallyRefunded;
        }

        private static decimal GetEffectivePlatformCommission(EscrowTransaction e)
        {
            if (e.EscrowStatus == EscrowStatus.PartiallyRefunded)
            {
                var remaining = Math.Max(0m, e.Amount - e.RefundAmount);
                return e.SettledAt.HasValue
                    ? Math.Round(remaining * (e.CommissionRate / 100m), 2)
                    : remaining;
            }
            return e.CommissionAmount;
        }

        private static decimal GetEffectiveExpertReceivable(EscrowTransaction e)
        {
            if (e.EscrowStatus == EscrowStatus.PartiallyRefunded)
            {
                if (!e.SettledAt.HasValue) return 0m;
                var remaining = Math.Max(0m, e.Amount - e.RefundAmount);
                return remaining - Math.Round(remaining * (e.CommissionRate / 100m), 2);
            }
            return e.ExpertReceivable;
        }

        private static decimal CalcGrowthPercent(decimal current, decimal previous)
        {
            if (previous == 0m) return current > 0m ? 100m : 0m;
            return Math.Round((current - previous) * 100m / Math.Abs(previous), 2);
        }

        private static string EvaluateSeverity(int pendingCount, int overdueOrCriticalCount, int warningThreshold)
        {
            if (overdueOrCriticalCount > 0 || (warningThreshold > 0 && pendingCount >= warningThreshold * 2))
                return "CRITICAL";
            if (warningThreshold > 0 && pendingCount >= warningThreshold)
                return "WARNING";
            return "NORMAL";
        }

        private static string FormatBucketLabel(DateTimeOffset timestamp, string granularity)
        {
            // Quy đổi sang giờ Việt Nam (UTC+7) để giao dịch từ 00:00-06:59 sáng VN không bị đẩy lùi về ngày hôm trước
            var vnTime = timestamp.ToOffset(VietnamOffset).DateTime;
            return granularity switch
            {
                "MONTH" => vnTime.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                "WEEK" => $"{ISOWeek.GetYear(vnTime)}-W{ISOWeek.GetWeekOfYear(vnTime):D2}",
                _ => vnTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            };
        }

        private static AdminDashboardConfigDto MapConfigToDto(AdminDashboardConfiguration entity)
        {
            List<string> widgets;
            try
            {
                widgets = string.IsNullOrWhiteSpace(entity.EnabledWidgetsJson)
                    ? ValidWidgets.ToList()
                    : JsonSerializer.Deserialize<List<string>>(entity.EnabledWidgetsJson) ?? ValidWidgets.ToList();
            }
            catch
            {
                widgets = ValidWidgets.ToList();
            }

            return new AdminDashboardConfigDto
            {
                DefaultDateRangeDays = entity.DefaultDateRangeDays,
                MaxDateRangeDays = entity.MaxDateRangeDays,
                DefaultTrendGranularity = entity.DefaultTrendGranularity,
                TopExpertsLimit = entity.TopExpertsLimit,
                TopPlansLimit = entity.TopPlansLimit,
                RecentActivitiesLimit = entity.RecentActivitiesLimit,
                PendingExpertAppWarningThreshold = entity.PendingExpertAppWarningThreshold,
                PendingWithdrawalWarningThreshold = entity.PendingWithdrawalWarningThreshold,
                OpenDisputeWarningThreshold = entity.OpenDisputeWarningThreshold,
                FlaggedReviewWarningThreshold = entity.FlaggedReviewWarningThreshold,
                PendingAiGroupWarningThreshold = entity.PendingAiGroupWarningThreshold,
                PendingWithdrawalSlaHours = entity.PendingWithdrawalSlaHours,
                ExpertAppSlaHours = entity.ExpertAppSlaHours,
                LowOcrConfidenceWarningRatePercent = entity.LowOcrConfidenceWarningRatePercent,
                HighValueWithdrawalAlertVnd = entity.HighValueWithdrawalAlertVnd,
                QuotaNearLimitPercent = entity.QuotaNearLimitPercent,
                CacheTtlSeconds = entity.CacheTtlSeconds,
                EnabledWidgets = widgets,
                UpdatedAt = entity.UpdatedAt
            };
        }

        private static void ApplyConfigFromDto(AdminDashboardConfigDto dto, AdminDashboardConfiguration entity)
        {
            entity.DefaultDateRangeDays = dto.DefaultDateRangeDays;
            entity.MaxDateRangeDays = dto.MaxDateRangeDays;
            entity.DefaultTrendGranularity = dto.DefaultTrendGranularity;
            entity.TopExpertsLimit = dto.TopExpertsLimit;
            entity.TopPlansLimit = dto.TopPlansLimit;
            entity.RecentActivitiesLimit = dto.RecentActivitiesLimit;
            entity.PendingExpertAppWarningThreshold = dto.PendingExpertAppWarningThreshold;
            entity.PendingWithdrawalWarningThreshold = dto.PendingWithdrawalWarningThreshold;
            entity.OpenDisputeWarningThreshold = dto.OpenDisputeWarningThreshold;
            entity.FlaggedReviewWarningThreshold = dto.FlaggedReviewWarningThreshold;
            entity.PendingAiGroupWarningThreshold = dto.PendingAiGroupWarningThreshold;
            entity.PendingWithdrawalSlaHours = dto.PendingWithdrawalSlaHours;
            entity.ExpertAppSlaHours = dto.ExpertAppSlaHours;
            entity.LowOcrConfidenceWarningRatePercent = dto.LowOcrConfidenceWarningRatePercent;
            entity.HighValueWithdrawalAlertVnd = dto.HighValueWithdrawalAlertVnd;
            entity.QuotaNearLimitPercent = dto.QuotaNearLimitPercent;
            entity.CacheTtlSeconds = dto.CacheTtlSeconds;
            entity.EnabledWidgetsJson = JsonSerializer.Serialize(dto.EnabledWidgets);
        }
    }
}
