using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSellerShipments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrderShipments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SellerName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    SellerContactEmail = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CarrierName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TrackingNumber = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    TrackingUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    EstimatedDeliveryAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderShipments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderShipments_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OrderShipmentItems",
                columns: table => new
                {
                    ShipmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderShipmentItems", x => new { x.ShipmentId, x.OrderItemId });
                    table.ForeignKey(
                        name: "FK_OrderShipmentItems_OrderItems_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItems",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderShipmentItems_OrderShipments_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "OrderShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OrderShipmentStatusHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ShipmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Location = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderShipmentStatusHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderShipmentStatusHistory_OrderShipments_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "OrderShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderShipmentItems_OrderItemId",
                table: "OrderShipmentItems",
                column: "OrderItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderShipments_OrderId_SellerName_SellerContactEmail",
                table: "OrderShipments",
                columns: new[] { "OrderId", "SellerName", "SellerContactEmail" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderShipmentStatusHistory_ShipmentId_OccurredAtUtc",
                table: "OrderShipmentStatusHistory",
                columns: new[] { "ShipmentId", "OccurredAtUtc" });

            migrationBuilder.Sql(
                "INSERT INTO OrderShipments " +
                "(Id, OrderId, SellerName, SellerContactEmail, Status, CarrierName, TrackingNumber, TrackingUrl, EstimatedDeliveryAtUtc, CreatedAtUtc) " +
                "SELECT NEWID(), o.Id, oi.SellerName, oi.SellerContactEmail, o.Status, o.CarrierName, o.TrackingNumber, o.TrackingUrl, o.EstimatedDeliveryAtUtc, o.CreatedAtUtc " +
                "FROM Orders o INNER JOIN OrderItems oi ON oi.OrderId = o.Id " +
                "GROUP BY o.Id, oi.SellerName, oi.SellerContactEmail, o.Status, o.CarrierName, o.TrackingNumber, o.TrackingUrl, o.EstimatedDeliveryAtUtc, o.CreatedAtUtc;" +
                "INSERT INTO OrderShipmentItems (ShipmentId, OrderItemId) " +
                "SELECT s.Id, oi.Id FROM OrderShipments s INNER JOIN OrderItems oi " +
                "ON oi.OrderId = s.OrderId AND oi.SellerName = s.SellerName AND oi.SellerContactEmail = s.SellerContactEmail;" +
                "INSERT INTO OrderShipmentStatusHistory (Id, ShipmentId, Status, Description, Location, OccurredAtUtc) " +
                "SELECT NEWID(), Id, Status, 'Shipment created from existing order tracking details.', NULL, CreatedAtUtc FROM OrderShipments;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderShipmentItems");

            migrationBuilder.DropTable(
                name: "OrderShipmentStatusHistory");

            migrationBuilder.DropTable(
                name: "OrderShipments");
        }
    }
}
