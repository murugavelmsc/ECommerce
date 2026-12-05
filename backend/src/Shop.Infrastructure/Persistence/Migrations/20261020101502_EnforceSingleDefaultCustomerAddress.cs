using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceSingleDefaultCustomerAddress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "WITH RankedDefaults AS (" +
                "SELECT Id, ROW_NUMBER() OVER (PARTITION BY CustomerId ORDER BY CreatedAtUtc, Id) AS RowNumber " +
                "FROM CustomerAddresses WHERE IsDefault = 1) " +
                "UPDATE CustomerAddresses SET IsDefault = 0 " +
                "FROM CustomerAddresses INNER JOIN RankedDefaults ON CustomerAddresses.Id = RankedDefaults.Id " +
                "WHERE RankedDefaults.RowNumber > 1;");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAddresses_CustomerId",
                table: "CustomerAddresses",
                column: "CustomerId",
                unique: true,
                filter: "[IsDefault] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CustomerAddresses_CustomerId",
                table: "CustomerAddresses");
        }
    }
}
