using System;

namespace TaxKeepVN.Domain.Entities
{
    /// <summary>
    /// Bảng cấu hình động cho Admin Dashboard tổng hệ thống (Zero-Hardcode).
    /// Admin có thể chỉnh sửa mọi ngưỡng cảnh báo, khoảng thời gian mặc định, giới hạn top N, SLA và cache TTL qua API.
    /// </summary>
    public class AdminDashboardConfiguration
    {
        public int Id { get; set; } = 1;

        // ── Khoảng thời gian & Biểu đồ ──────────────────────────────────────────
        /// <summary>Số ngày mặc định khi mở Dashboard nếu FE không truyền fromDate/toDate (mặc định: 30)</summary>
        public int DefaultDateRangeDays { get; set; } = 30;

        /// <summary>Số ngày tối đa cho phép truy vấn một lần để bảo vệ hiệu năng DB (mặc định: 365)</summary>
        public int MaxDateRangeDays { get; set; } = 365;

        /// <summary>Độ mịn mặc định của biểu đồ xu hướng: DAY | WEEK | MONTH (mặc định: DAY)</summary>
        public string DefaultTrendGranularity { get; set; } = "DAY";

        // ── Giới hạn hiển thị Top BXH & Hoạt động gần đây ───────────────────────
        /// <summary>Số lượng chuyên gia hiển thị trong Top Chuyên gia (mặc định: 5)</summary>
        public int TopExpertsLimit { get; set; } = 5;

        /// <summary>Số lượng gói dịch vụ hiển thị trong bảng phân bổ Top Gói (mặc định: 5)</summary>
        public int TopPlansLimit { get; set; } = 5;

        /// <summary>Số lượng sự kiện gần đây hiển thị ở Recent Activity Feed (mặc định: 10)</summary>
        public int RecentActivitiesLimit { get; set; } = 10;

        // ── Ngưỡng cảnh báo Action Queue (WARNING / CRITICAL) ───────────────────
        /// <summary>Ngưỡng cảnh báo số hồ sơ đăng ký chuyên gia đang chờ duyệt</summary>
        public int PendingExpertAppWarningThreshold { get; set; } = 5;

        /// <summary>Ngưỡng cảnh báo số yêu cầu rút tiền đang chờ xử lý</summary>
        public int PendingWithdrawalWarningThreshold { get; set; } = 5;

        /// <summary>Ngưỡng cảnh báo số khiếu nại/tranh chấp chờ Admin phán quyết</summary>
        public int OpenDisputeWarningThreshold { get; set; } = 3;

        /// <summary>Ngưỡng cảnh báo số đánh giá bị gắn cờ tiêu cực chưa kiểm duyệt</summary>
        public int FlaggedReviewWarningThreshold { get; set; } = 5;

        /// <summary>Ngưỡng cảnh báo số nhóm người phụ thuộc AI đề xuất chưa được Admin kích hoạt</summary>
        public int PendingAiGroupWarningThreshold { get; set; } = 1;

        // ── Ngưỡng SLA & Vận hành ───────────────────────────────────────────────
        /// <summary>Số giờ SLA xử lý yêu cầu rút tiền trước khi bị đánh dấu quá hạn (mặc định: 24h)</summary>
        public int PendingWithdrawalSlaHours { get; set; } = 24;

        /// <summary>Số giờ SLA thẩm định hồ sơ chuyên gia trước khi bị đánh dấu quá hạn (mặc định: 48h)</summary>
        public int ExpertAppSlaHours { get; set; } = 48;

        /// <summary>Tỷ lệ % chứng từ OCR không đạt ngưỡng tin cậy để phát cảnh báo (mặc định: 15%)</summary>
        public decimal LowOcrConfidenceWarningRatePercent { get; set; } = 15m;

        /// <summary>Giá trị lệnh rút tiền (VNĐ) trở lên sẽ được đánh cờ giá trị lớn cần chú ý (mặc định: 5,000,000)</summary>
        public decimal HighValueWithdrawalAlertVnd { get; set; } = 5000000m;

        /// <summary>Tỷ lệ % sử dụng quota AI/OCR trở lên được tính là sắp chạm trần hạn mức (mặc định: 80%)</summary>
        public int QuotaNearLimitPercent { get; set; } = 80;

        // ── Cache & Widgets ─────────────────────────────────────────────────────
        /// <summary>Thời gian cache Redis cho dữ liệu Dashboard (giây, 0 = tắt cache, mặc định: 120s)</summary>
        public int CacheTtlSeconds { get; set; } = 120;

        /// <summary>Danh sách mã widget đang bật trên giao diện Admin Dashboard (JSON array)</summary>
        public string EnabledWidgetsJson { get; set; } = "[\"overview\",\"action_queue\",\"revenue_trends\",\"operations\",\"top_performers\"]";

        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
