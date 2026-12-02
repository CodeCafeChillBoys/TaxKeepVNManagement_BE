using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace TaxKeepVN.Application.DTOs.AdminDashboard
{
    // ══════════════════════════════════════════════════════════════════════════════
    //  1. CẤU HÌNH ĐỘNG ADMIN DASHBOARD (ZERO-HARDCODE)
    // ══════════════════════════════════════════════════════════════════════════════

    public class AdminDashboardConfigDto
    {
        [Range(1, 365, ErrorMessage = "DefaultDateRangeDays phải từ 1 đến 365 ngày.")]
        public int DefaultDateRangeDays { get; set; } = 30;

        [Range(30, 1095, ErrorMessage = "MaxDateRangeDays phải từ 30 đến 1095 ngày.")]
        public int MaxDateRangeDays { get; set; } = 365;

        [Required]
        [RegularExpression("^(DAY|WEEK|MONTH)$", ErrorMessage = "DefaultTrendGranularity chỉ chấp nhận DAY, WEEK hoặc MONTH.")]
        public string DefaultTrendGranularity { get; set; } = "DAY";

        [Range(1, 50, ErrorMessage = "TopExpertsLimit phải từ 1 đến 50.")]
        public int TopExpertsLimit { get; set; } = 5;

        [Range(1, 50, ErrorMessage = "TopPlansLimit phải từ 1 đến 50.")]
        public int TopPlansLimit { get; set; } = 5;

        [Range(1, 100, ErrorMessage = "RecentActivitiesLimit phải từ 1 đến 100.")]
        public int RecentActivitiesLimit { get; set; } = 10;

        [Range(1, 1000)]
        public int PendingExpertAppWarningThreshold { get; set; } = 5;

        [Range(1, 1000)]
        public int PendingWithdrawalWarningThreshold { get; set; } = 5;

        [Range(1, 1000)]
        public int OpenDisputeWarningThreshold { get; set; } = 3;

        [Range(1, 1000)]
        public int FlaggedReviewWarningThreshold { get; set; } = 5;

        [Range(1, 1000)]
        public int PendingAiGroupWarningThreshold { get; set; } = 1;

        [Range(1, 720)]
        public int PendingWithdrawalSlaHours { get; set; } = 24;

        [Range(1, 720)]
        public int ExpertAppSlaHours { get; set; } = 48;

        [Range(0, 100)]
        public decimal LowOcrConfidenceWarningRatePercent { get; set; } = 15m;

        [Range(0, 10000000000)]
        public decimal HighValueWithdrawalAlertVnd { get; set; } = 5000000m;

        [Range(1, 100)]
        public int QuotaNearLimitPercent { get; set; } = 80;

        [Range(0, 86400, ErrorMessage = "CacheTtlSeconds phải từ 0 đến 86400 giây.")]
        public int CacheTtlSeconds { get; set; } = 120;

        public List<string> EnabledWidgets { get; set; } = new()
        {
            "overview",
            "action_queue",
            "revenue_trends",
            "operations",
            "top_performers"
        };

        public DateTimeOffset? UpdatedAt { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════════
    //  2. KHỐI A — OVERVIEW (KPI TỔNG HỢP & TĂNG TRƯỞNG KỲ TRƯỚC)
    // ══════════════════════════════════════════════════════════════════════════════

    public class AdminDashboardOverviewDto
    {
        public DateTimeOffset FromDate { get; set; }
        public DateTimeOffset ToDate { get; set; }
        public DateTimeOffset? PreviousFromDate { get; set; }
        public DateTimeOffset? PreviousToDate { get; set; }
        public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;

        public UserKpiSummaryDto Users { get; set; } = new();
        public RevenueKpiSummaryDto Revenue { get; set; } = new();
        public ConsultationKpiSummaryDto Consultations { get; set; } = new();
        public TaxOperationsKpiSummaryDto TaxOperations { get; set; } = new();
    }

    public class UserKpiSummaryDto
    {
        public int TotalUsers { get; set; }
        public int NewUsersInPeriod { get; set; }
        public decimal? NewUsersGrowthPercent { get; set; }
        public int VerifiedEmailUsers { get; set; }
        public int ActiveExperts { get; set; }
        public Dictionary<string, int> UsersByRole { get; set; } = new();
    }

    public class RevenueKpiSummaryDto
    {
        /// <summary>Tổng doanh thu thuần của nền tảng = SubscriptionRevenue + PlatformCommissionRevenue</summary>
        public decimal TotalPlatformRevenue { get; set; }
        public decimal? TotalPlatformRevenueGrowthPercent { get; set; }

        /// <summary>Doanh thu từ các gói Subscription trả phí trong kỳ</summary>
        public decimal SubscriptionRevenue { get; set; }
        public decimal? SubscriptionRevenueGrowthPercent { get; set; }

        /// <summary>Doanh thu hoa hồng sàn từ các giao dịch tư vấn Escrow trong kỳ</summary>
        public decimal PlatformCommissionRevenue { get; set; }

        /// <summary>Tổng giá trị giao dịch tư vấn (GMV) chảy qua Escrow trong kỳ</summary>
        public decimal ConsultationGmv { get; set; }

        /// <summary>Tổng tiền đang tạm giữ trong ví Escrow hiện tại (HeldInEscrow + CoolingDown + Disputed)</summary>
        public decimal CurrentEscrowHeldAmount { get; set; }

        /// <summary>Tổng tiền đã hoàn trả trong kỳ (Escrow refund)</summary>
        public decimal TotalRefundedAmount { get; set; }
    }

    public class ConsultationKpiSummaryDto
    {
        public int TotalBookingsInPeriod { get; set; }
        public decimal? BookingsGrowthPercent { get; set; }
        public int CompletedBookings { get; set; }
        public int CancelledOrExpiredBookings { get; set; }
        public int UnderDisputeBookings { get; set; }
        public decimal CompletionRatePercent { get; set; }
        public decimal AverageExpertRating { get; set; }
        public int TotalPublishedReviews { get; set; }
    }

    public class TaxOperationsKpiSummaryDto
    {
        public int LockedSettlementDossiersInPeriod { get; set; }
        public int TotalLockedSettlementDossiers { get; set; }
        public decimal TotalRefundAmountCalculated { get; set; }
        public decimal TotalDueAmountCalculated { get; set; }
        public int OcrDocumentsInPeriod { get; set; }
        public decimal OcrPassRatePercent { get; set; }
        public int TotalActiveDependents { get; set; }
        public int AiQuestionsUsedCurrentMonth { get; set; }
        public int OcrScansUsedCurrentMonth { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════════
    //  3. KHỐI B — ACTION QUEUE (TRUNG TÂM VIỆC CẦN ADMIN XỬ LÝ NGAY)
    // ══════════════════════════════════════════════════════════════════════════════

    public class AdminActionQueueDto
    {
        public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;
        public int TotalPendingItems { get; set; }
        public string OverallSeverity { get; set; } = "NORMAL"; // NORMAL | WARNING | CRITICAL
        public List<ActionQueueItemDto> Items { get; set; } = new();
    }

    public class ActionQueueItemDto
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public int PendingCount { get; set; }
        public int OverdueSlaCount { get; set; }
        public int WarningThreshold { get; set; }
        public string Severity { get; set; } = "NORMAL"; // NORMAL | WARNING | CRITICAL
        public decimal? TotalAmountVnd { get; set; }
        public int? HighValueCount { get; set; }
        public string ActionPath { get; set; } = string.Empty;
        public string? Note { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════════
    //  4. KHỐI C — REVENUE TRENDS & FINANCIALS (BIỂU ĐỒ DOANH THU & DÒNG TIỀN)
    // ══════════════════════════════════════════════════════════════════════════════

    public class AdminRevenueTrendsDto
    {
        public DateTimeOffset FromDate { get; set; }
        public DateTimeOffset ToDate { get; set; }
        public string Granularity { get; set; } = "DAY";
        public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;

        public List<RevenueTrendPointDto> TimeSeries { get; set; } = new();
        public List<PlanRevenueBreakdownDto> SubscriptionByPlan { get; set; } = new();
        public Dictionary<string, decimal> SubscriptionByBillingCycle { get; set; } = new();
        public WalletCashflowSummaryDto WalletCashflow { get; set; } = new();
    }

    public class RevenueTrendPointDto
    {
        public string PeriodLabel { get; set; } = string.Empty;
        public decimal SubscriptionRevenue { get; set; }
        public decimal PlatformCommissionRevenue { get; set; }
        public decimal TotalPlatformRevenue { get; set; }
        public decimal ConsultationGmv { get; set; }
        public decimal RefundedAmount { get; set; }
        public int BookingCount { get; set; }
        public int PaidSubscriptionCount { get; set; }
    }

    public class PlanRevenueBreakdownDto
    {
        public Guid PlanId { get; set; }
        public string PlanName { get; set; } = string.Empty;
        public string Slug { get; set; } = string.Empty;
        public int ActiveSubscribers { get; set; }
        public int PaidOrdersInPeriod { get; set; }
        public decimal RevenueInPeriod { get; set; }
    }

    public class WalletCashflowSummaryDto
    {
        public decimal TotalAvailableBalance { get; set; }
        public decimal TotalFrozenBalance { get; set; }
        public decimal TotalExpertEarnedAllTime { get; set; }
        public decimal TotalWithdrawnCompletedInPeriod { get; set; }
        public decimal PendingWithdrawalAmount { get; set; }
        public int PendingWithdrawalCount { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════════
    //  5. KHỐI D — OPERATIONS (VẬN HÀNH THUẾ, OCR, NGƯỜI PHỤ THUỘC & AI QUOTA)
    // ══════════════════════════════════════════════════════════════════════════════

    public class AdminOperationsMetricsDto
    {
        public int TaxYear { get; set; }
        public DateTimeOffset FromDate { get; set; }
        public DateTimeOffset ToDate { get; set; }
        public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;

        public SettlementFunnelDto SettlementFunnel { get; set; } = new();
        public OcrHealthMetricsDto OcrHealth { get; set; } = new();
        public DependentMetricsDto Dependents { get; set; } = new();
        public AiQuotaMetricsDto AiQuota { get; set; } = new();
    }

    public class SettlementFunnelDto
    {
        public int DraftTaxPeriods { get; set; }
        public int SubmittedTaxPeriods { get; set; }
        public int DraftDossiers { get; set; }
        public int LockedDossiers { get; set; }
        public int ExportedZipDossiers { get; set; }
        public decimal TotalTaxPayable { get; set; }
        public decimal TotalRefundAmount { get; set; }
        public decimal TotalDueAmount { get; set; }
    }

    public class OcrHealthMetricsDto
    {
        public int TotalDocumentsInPeriod { get; set; }
        public int PassedThresholdCount { get; set; }
        public int FailedThresholdCount { get; set; }
        public decimal PassRatePercent { get; set; }
        public decimal LowConfidenceRatePercent { get; set; }
        public decimal AverageConfidence { get; set; }
        public bool IsLowConfidenceWarning { get; set; }
        public Dictionary<string, int> ByDocType { get; set; } = new();
        public Dictionary<string, int> ByStatus { get; set; } = new();
    }

    public class DependentMetricsDto
    {
        public int TotalActiveDependents { get; set; }
        public int ProfileCompleteCount { get; set; }
        public int ProfileIncompleteCount { get; set; }
        public decimal ProfileCompletionRatePercent { get; set; }
        public int PendingAiSuggestedGroups { get; set; }
        public Dictionary<string, int> ByGroup { get; set; } = new();
        public Dictionary<string, int> ByRelationship { get; set; } = new();
    }

    public class AiQuotaMetricsDto
    {
        public string CurrentPeriodMonth { get; set; } = string.Empty;
        public int TotalAiQuestionsUsed { get; set; }
        public int TotalOcrScansUsed { get; set; }
        public int ActiveUsersUsingQuota { get; set; }
        public int UsersNearAiLimitCount { get; set; }
        public int UsersNearOcrLimitCount { get; set; }
        public int QuotaNearLimitPercentThreshold { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════════
    //  6. KHỐI E — TOP PERFORMERS & RECENT ACTIVITY FEED
    // ══════════════════════════════════════════════════════════════════════════════

    public class AdminTopPerformersDto
    {
        public DateTimeOffset FromDate { get; set; }
        public DateTimeOffset ToDate { get; set; }
        public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;

        public List<TopExpertPerformanceDto> TopExperts { get; set; } = new();
        public List<TopSpecializationMetricsDto> TopSpecializations { get; set; } = new();
        public List<RecentAdminActivityDto> RecentActivities { get; set; } = new();
    }

    public class TopExpertPerformanceDto
    {
        public Guid ExpertProfileId { get; set; }
        public Guid UserId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string JobTitle { get; set; } = string.Empty;
        public decimal Rating { get; set; }
        public int TotalReviews { get; set; }
        public int CompletedBookingsInPeriod { get; set; }
        public decimal NetRevenueInPeriod { get; set; }
        public decimal PlatformCommissionGenerated { get; set; }
    }

    public class TopSpecializationMetricsDto
    {
        public int SpecializationId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int BookingCountInPeriod { get; set; }
        public decimal TotalFeeInPeriod { get; set; }
    }

    public class RecentAdminActivityDto
    {
        public string ActivityType { get; set; } = string.Empty; // SUBSCRIPTION_PAID | WITHDRAWAL_REQUEST | DISPUTE_OPENED | EXPERT_APP_SUBMITTED | SETTLEMENT_LOCKED
        public Guid EntityId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal? AmountVnd { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTimeOffset OccurredAt { get; set; }
    }
}
