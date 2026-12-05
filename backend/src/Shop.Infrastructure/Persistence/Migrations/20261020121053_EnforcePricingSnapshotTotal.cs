using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforcePricingSnapshotTotal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_TotalMatchesPricingSnapshot",
                table: "Orders",
                sql: "[TotalAmount] = [SubtotalAmount] - [PromotionDiscountAmount] + [ShippingAmount] + [TaxAmount]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_TotalMatchesPricingSnapshot",
                table: "Orders");
        }
    }
}
