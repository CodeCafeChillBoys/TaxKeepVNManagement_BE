using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TaxKeepVN.Application.DTOs.AdminDashboard;
using TaxKeepVN.Application.DTOs.Responses;
using TaxKeepVN.Application.Service.Interfaces;
using TaxKeepVNManagementSystem.Attributes;

namespace TaxKeepVNManagementSystem.Controllers
{
    /// <summary>
    /// Controller Admin Dashboard tổng hệ thống — KPI, Hàng đợi xử lý, Biểu đồ doanh thu,
    /// Vận hành Thuế/OCR/AI, Top Performers và Cấu hình động (Zero-Hardcode).
    /// </summary>
    [ApiController]
    [Route("api/v1/admin/dashboard")]
    [Produces("application/json")]
    [Tags("Admin - Dashboard (Tổng quan hệ thống & Cấu hình động)")]
    public class AdminDashboardController : ControllerBase
    {
        private readonly IAdminDashboardService _dashboardService;

        public AdminDashboardController(IAdminDashboardService dashboardService)
        {
            _dashboardService = dashboardService;
        }

        /// <summary>
        /// [Admin] KPI tổng hợp toàn hệ thống (Users, Doanh thu Sàn, Tư vấn, Thuế/OCR/AI) kèm % tăng trưởng kỳ trước.
        /// GET /api/v1/admin/dashboard/overview
        /// </summary>
        [HttpGet("overview")]
        [HasPermission("admin.dashboard.view")]
        [ProducesResponseType(typeof(ApiResponse<AdminDashboardOverviewDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetOverview(
            [FromQuery] DateTimeOffset? fromDate = null,
            [FromQuery] DateTimeOffset? toDate = null,
            [FromQuery] bool comparePrevious = true,
            [FromQuery] bool bypassCache = false)
        {
            var data = await _dashboardService.GetOverviewAsync(fromDate, toDate, comparePrevious, bypassCache);
            return Ok(ApiResponse<AdminDashboardOverviewDto>.Ok(data, "Lấy tổng quan hệ thống thành công."));
        }

        /// <summary>
        /// [Admin] Trung tâm việc cần xử lý ngay (Hồ sơ chuyên gia, Tranh chấp, Rút tiền, Review gắn cờ, Nhóm NPT AI) kèm cảnh báo SLA.
        /// GET /api/v1/admin/dashboard/action-queue
        /// </summary>
        [HttpGet("action-queue")]
        [HasPermission("admin.dashboard.view")]
        [ProducesResponseType(typeof(ApiResponse<AdminActionQueueDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetActionQueue([FromQuery] bool bypassCache = false)
        {
            var data = await _dashboardService.GetActionQueueAsync(bypassCache);
            return Ok(ApiResponse<AdminActionQueueDto>.Ok(data, "Lấy danh sách hàng đợi cần xử lý thành công."));
        }

        /// <summary>
        /// [Admin] Biểu đồ xu hướng doanh thu hợp nhất (Subscription + Hoa hồng Escrow), phân bổ gói và dòng tiền ví.
        /// GET /api/v1/admin/dashboard/revenue-trends
        /// </summary>
        [HttpGet("revenue-trends")]
        [HasPermission("admin.dashboard.view")]
        [ProducesResponseType(typeof(ApiResponse<AdminRevenueTrendsDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetRevenueTrends(
            [FromQuery] DateTimeOffset? fromDate = null,
            [FromQuery] DateTimeOffset? toDate = null,
            [FromQuery] string? granularity = null,
            [FromQuery] bool bypassCache = false)
        {
            var data = await _dashboardService.GetRevenueTrendsAsync(fromDate, toDate, granularity, bypassCache);
            return Ok(ApiResponse<AdminRevenueTrendsDto>.Ok(data, "Lấy biểu đồ doanh thu và dòng tiền thành công."));
        }

        /// <summary>
        /// [Admin] Chỉ số vận hành nghiệp vụ Thuế (Quyết toán, OCR, Người phụ thuộc, tiêu thụ AI/OCR Quota).
        /// GET /api/v1/admin/dashboard/operations
        /// </summary>
        [HttpGet("operations")]
        [HasPermission("admin.dashboard.view")]
        [ProducesResponseType(typeof(ApiResponse<AdminOperationsMetricsDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetOperations(
            [FromQuery] int? taxYear = null,
            [FromQuery] DateTimeOffset? fromDate = null,
            [FromQuery] DateTimeOffset? toDate = null,
            [FromQuery] bool bypassCache = false)
        {
            var data = await _dashboardService.GetOperationsMetricsAsync(taxYear, fromDate, toDate, bypassCache);
            return Ok(ApiResponse<AdminOperationsMetricsDto>.Ok(data, "Lấy chỉ số vận hành nghiệp vụ thuế và AI thành công."));
        }

        /// <summary>
        /// [Admin] Top Chuyên gia, Top Chuyên khoa và luồng hoạt động hệ thống gần đây.
        /// GET /api/v1/admin/dashboard/top-performers
        /// </summary>
        [HttpGet("top-performers")]
        [HasPermission("admin.dashboard.view")]
        [ProducesResponseType(typeof(ApiResponse<AdminTopPerformersDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetTopPerformers(
            [FromQuery] DateTimeOffset? fromDate = null,
            [FromQuery] DateTimeOffset? toDate = null,
            [FromQuery] bool bypassCache = false)
        {
            var data = await _dashboardService.GetTopPerformersAsync(fromDate, toDate, bypassCache);
            return Ok(ApiResponse<AdminTopPerformersDto>.Ok(data, "Lấy bảng xếp hạng và hoạt động gần đây thành công."));
        }

        /// <summary>
        /// [Admin] Lấy cấu hình động hiện tại của Admin Dashboard.
        /// GET /api/v1/admin/dashboard/config
        /// </summary>
        [HttpGet("config")]
        [HasPermission("admin.dashboard.config_manage")]
        [ProducesResponseType(typeof(ApiResponse<AdminDashboardConfigDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetConfig()
        {
            var config = await _dashboardService.GetConfigAsync();
            return Ok(ApiResponse<AdminDashboardConfigDto>.Ok(config, "Lấy cấu hình Admin Dashboard thành công."));
        }

        /// <summary>
        /// [Admin] Cập nhật cấu hình động cho Admin Dashboard (ngưỡng cảnh báo, SLA, mặc định thời gian, top N, cache TTL, widgets).
        /// PUT /api/v1/admin/dashboard/config
        /// </summary>
        [HttpPut("config")]
        [HasPermission("admin.dashboard.config_manage")]
        [ProducesResponseType(typeof(ApiResponse<AdminDashboardConfigDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> UpdateConfig([FromBody] AdminDashboardConfigDto request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ApiResponse<object>.ValidationFail(ModelState));

            var updated = await _dashboardService.UpdateConfigAsync(request);
            return Ok(ApiResponse<AdminDashboardConfigDto>.Ok(updated, "Cập nhật cấu hình Admin Dashboard thành công. Toàn bộ cache đã được làm mới."));
        }

        /// <summary>
        /// [Admin] Khôi phục cấu hình Admin Dashboard về giá trị mặc định.
        /// POST /api/v1/admin/dashboard/config/reset-defaults
        /// </summary>
        [HttpPost("config/reset-defaults")]
        [HasPermission("admin.dashboard.config_manage")]
        [ProducesResponseType(typeof(ApiResponse<AdminDashboardConfigDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ResetConfigDefaults()
        {
            var reset = await _dashboardService.ResetConfigToDefaultsAsync();
            return Ok(ApiResponse<AdminDashboardConfigDto>.Ok(reset, "Khôi phục cấu hình Admin Dashboard mặc định thành công."));
        }
    }
}
