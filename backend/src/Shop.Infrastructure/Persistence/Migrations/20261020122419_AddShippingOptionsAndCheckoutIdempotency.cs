using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddShippingOptionsAndCheckoutIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "Orders",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestFingerprint",
                table: "Orders",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShippingMethod",
                table: "Orders",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "Standard");

            migrationBuilder.AddColumn<Guid>(
                name: "ShippingOptionId",
                table: "Orders",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShippingOptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CountryCode = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Fee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EstimatedDeliveryDays = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingOptions", x => x.Id);
                    table.CheckConstraint("CK_ShippingOptions_EstimatedDeliveryDays_Range", "[EstimatedDeliveryDays] >= 1 AND [EstimatedDeliveryDays] <= 365");
                    table.CheckConstraint("CK_ShippingOptions_Fee_NonNegative", "[Fee] >= 0");
                });

            migrationBuilder.Sql(
                """
                INSERT INTO [ShippingOptions]
                    ([Id], [CountryCode], [Currency], [Name], [Fee], [EstimatedDeliveryDays], [IsActive])
                SELECT NEWID(), [CountryCode], [Currency], N'Standard', [ShippingFee], 5, [IsActive]
                FROM [TaxRules];
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CustomerId_IdempotencyKey",
                table: "Orders",
                columns: new[] { "CustomerId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_ShippingOptionId",
                table: "Orders",
                column: "ShippingOptionId");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOptions_CountryCode_Currency_IsActive",
                table: "ShippingOptions",
                columns: new[] { "CountryCode", "Currency", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingOptions_CountryCode_Currency_Name",
                table: "ShippingOptions",
                columns: new[] { "CountryCode", "Currency", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_ShippingOptions_ShippingOptionId",
                table: "Orders",
                column: "ShippingOptionId",
                principalTable: "ShippingOptions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_ShippingOptions_ShippingOptionId",
                table: "Orders");

            migrationBuilder.DropTable(
                name: "ShippingOptions");

            migrationBuilder.DropIndex(
                name: "IX_Orders_CustomerId_IdempotencyKey",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_ShippingOptionId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RequestFingerprint",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ShippingMethod",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ShippingOptionId",
                table: "Orders");
        }
    }
}
