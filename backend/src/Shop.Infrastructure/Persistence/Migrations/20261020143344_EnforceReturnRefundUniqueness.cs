using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceReturnRefundUniqueness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentRefunds_ReturnRequestId",
                table: "PaymentRefunds");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_ReturnRequestId",
                table: "PaymentRefunds",
                column: "ReturnRequestId",
                unique: true,
                filter: "[ReturnRequestId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentRefunds_ReturnRequestId",
                table: "PaymentRefunds");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_ReturnRequestId",
                table: "PaymentRefunds",
                column: "ReturnRequestId");
        }
    }
}
