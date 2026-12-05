using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAdminReportingIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_Status_CreatedAtUtc",
                table: "PaymentRefunds",
                columns: new[] { "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CreatedAtUtc_Status",
                table: "Orders",
                columns: new[] { "CreatedAtUtc", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Email",
                table: "Orders",
                column: "Email");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentRefunds_Status_CreatedAtUtc",
                table: "PaymentRefunds");

            migrationBuilder.DropIndex(
                name: "IX_Orders_CreatedAtUtc_Status",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_Email",
                table: "Orders");
        }
    }
}
