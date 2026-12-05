using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderPricingConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE [Orders] SET [SubtotalAmount] = [TotalAmount] WHERE [SubtotalAmount] = 0 AND [TotalAmount] > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_PromotionDiscountAmount_Range",
                table: "Orders",
                sql: "[PromotionDiscountAmount] >= 0 AND [PromotionDiscountAmount] <= [SubtotalAmount]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_ShippingAmount_NonNegative",
                table: "Orders",
                sql: "[ShippingAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_SubtotalAmount_NonNegative",
                table: "Orders",
                sql: "[SubtotalAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_TaxAmount_NonNegative",
                table: "Orders",
                sql: "[TaxAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_TaxRatePercentage_Range",
                table: "Orders",
                sql: "[TaxRatePercentage] >= 0 AND [TaxRatePercentage] <= 100");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_PromotionDiscountAmount_Range",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_ShippingAmount_NonNegative",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_SubtotalAmount_NonNegative",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_TaxAmount_NonNegative",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_TaxRatePercentage_Range",
                table: "Orders");
        }
    }
}
