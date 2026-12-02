using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TaxKeepVN.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAdminDashboardConfigurationAndPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "admin_dashboard_configurations",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    default_date_range_days = table.Column<int>(type: "integer", nullable: false, defaultValue: 30),
                    max_date_range_days = table.Column<int>(type: "integer", nullable: false, defaultValue: 365),
                    default_trend_granularity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "DAY"),
                    top_experts_limit = table.Column<int>(type: "integer", nullable: false, defaultValue: 5),
                    top_plans_limit = table.Column<int>(type: "integer", nullable: false, defaultValue: 5),
                    recent_activities_limit = table.Column<int>(type: "integer", nullable: false, defaultValue: 10),
                    pending_expert_app_warning_threshold = table.Column<int>(type: "integer", nullable: false, defaultValue: 5),
                    pending_withdrawal_warning_threshold = table.Column<int>(type: "integer", nullable: false, defaultValue: 5),
                    open_dispute_warning_threshold = table.Column<int>(type: "integer", nullable: false, defaultValue: 3),
                    flagged_review_warning_threshold = table.Column<int>(type: "integer", nullable: false, defaultValue: 5),
                    pending_ai_group_warning_threshold = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    pending_withdrawal_sla_hours = table.Column<int>(type: "integer", nullable: false, defaultValue: 24),
                    expert_app_sla_hours = table.Column<int>(type: "integer", nullable: false, defaultValue: 48),
                    low_ocr_confidence_warning_rate_percent = table.Column<decimal>(type: "numeric(5,2)", nullable: false, defaultValue: 15m),
                    high_value_withdrawal_alert_vnd = table.Column<decimal>(type: "numeric(18,2)", nullable: false, defaultValue: 5000000m),
                    quota_near_limit_percent = table.Column<int>(type: "integer", nullable: false, defaultValue: 80),
                    cache_ttl_seconds = table.Column<int>(type: "integer", nullable: false, defaultValue: 120),
                    enabled_widgets_json = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_admin_dashboard_configurations", x => x.id);
                });

            migrationBuilder.InsertData(
                table: "admin_dashboard_configurations",
                columns: new[] { "id", "cache_ttl_seconds", "default_date_range_days", "default_trend_granularity", "enabled_widgets_json", "expert_app_sla_hours", "flagged_review_warning_threshold", "high_value_withdrawal_alert_vnd", "low_ocr_confidence_warning_rate_percent", "max_date_range_days", "open_dispute_warning_threshold", "pending_ai_group_warning_threshold", "pending_expert_app_warning_threshold", "pending_withdrawal_sla_hours", "pending_withdrawal_warning_threshold", "quota_near_limit_percent", "recent_activities_limit", "top_experts_limit", "top_plans_limit", "updated_at" },
                values: new object[] { 1, 120, 30, "DAY", "[\"overview\",\"action_queue\",\"revenue_trends\",\"operations\",\"top_performers\"]", 48, 5, 5000000m, 15m, 365, 3, 1, 5, 24, 5, 80, 10, 5, 5, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            // Seed 2 quyền RBAC cho Admin Dashboard và gán tự động cho role 'admin'
            migrationBuilder.Sql(@"
                SELECT setval(pg_get_serial_sequence('permissions', 'id'), COALESCE((SELECT MAX(id) FROM permissions), 1), true);

                INSERT INTO permissions (code, name, group_name)
                VALUES
                    ('admin.dashboard.view', 'Xem Dashboard tổng quan hệ thống (KPI, doanh thu, hàng đợi xử lý, vận hành)', 'Quản trị Hệ thống'),
                    ('admin.dashboard.config_manage', 'Cấu hình động Admin Dashboard (ngưỡng cảnh báo, SLA, mặc định thời gian, cache)', 'Quản trị Hệ thống')
                ON CONFLICT (code) DO NOTHING;

                INSERT INTO role_permissions (role_id, permission_id)
                SELECT r.id, p.id
                FROM roles r
                CROSS JOIN permissions p
                WHERE LOWER(r.code) = 'admin'
                  AND p.code IN ('admin.dashboard.view', 'admin.dashboard.config_manage')
                ON CONFLICT (role_id, permission_id) DO NOTHING;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                DELETE FROM role_permissions
                WHERE permission_id IN (
                    SELECT id FROM permissions WHERE code IN ('admin.dashboard.view', 'admin.dashboard.config_manage')
                );
                DELETE FROM permissions
                WHERE code IN ('admin.dashboard.view', 'admin.dashboard.config_manage');
            ");

            migrationBuilder.DropTable(
                name: "admin_dashboard_configurations");
        }
    }
}
