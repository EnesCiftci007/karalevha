using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Karalevha.API.Migrations
{
    /// <inheritdoc />
    public partial class MarketCartDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "MarketOrders",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CartId",
                table: "MarketOrders",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactPreference",
                table: "MarketOrders",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "site");

            migrationBuilder.AddColumn<string>(
                name: "Delivery",
                table: "MarketOrders",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "elden");

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "MarketOrders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ShippingFee",
                table: "MarketOrders",
                type: "numeric(10,2)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MarketOrders_CartId",
                table: "MarketOrders",
                column: "CartId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MarketOrders_CartId",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "CartId",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "ContactPreference",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "Delivery",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "ShippingFee",
                table: "MarketOrders");
        }
    }
}
