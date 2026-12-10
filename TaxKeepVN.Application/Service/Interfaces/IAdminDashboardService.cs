using System;
using System.Threading.Tasks;
using TaxKeepVN.Application.DTOs.AdminDashboard;

namespace TaxKeepVN.Application.Service.Interfaces
{
    /// <summary>
    /// Service tổng hợp dữ liệu Admin Dashboard toàn hệ thống & quản trị cấu hình Dashboard động (Zero-Hardcode).
    /// </summary>
    public interface IAdminDashboardService
    {
        Task<AdminDashboardOverviewDto> GetOverviewAsync(
            DateTimeOffset? fromDate = null,
            DateTimeOffset? toDate = null,
            bool comparePrevious = true,
            bool bypassCache = false);

        Task<AdminActionQueueDto> GetActionQueueAsync(bool bypassCache = false);

        Task<AdminRevenueTrendsDto> GetRevenueTrendsAsync(
            DateTimeOffset? fromDate = null,
            DateTimeOffset? toDate = null,
            string? granularity = null,
            bool bypassCache = false);

        Task<AdminOperationsMetricsDto> GetOperationsMetricsAsync(
            int? taxYear = null,
            DateTimeOffset? fromDate = null,
            DateTimeOffset? toDate = null,
            bool bypassCache = false);

        Task<AdminTopPerformersDto> GetTopPerformersAsync(
            DateTimeOffset? fromDate = null,
            DateTimeOffset? toDate = null,
            bool bypassCache = false);

        Task<AdminDashboardConfigDto> GetConfigAsync();
        Task<AdminDashboardConfigDto> UpdateConfigAsync(AdminDashboardConfigDto request);
        Task<AdminDashboardConfigDto> ResetConfigToDefaultsAsync();
    }
}
