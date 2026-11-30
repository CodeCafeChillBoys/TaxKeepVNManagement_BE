using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaxKeepVN.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTopFeaturedExpertsLimitToExpertSearchConfig : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "top_featured_experts_limit",
                table: "expert_search_configurations",
                type: "integer",
                nullable: false,
                defaultValue: 6);

            migrationBuilder.UpdateData(
                table: "expert_search_configurations",
                keyColumn: "id",
                keyValue: 1,
                column: "top_featured_experts_limit",
                value: 6);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "top_featured_experts_limit",
                table: "expert_search_configurations");
        }
    }
}
