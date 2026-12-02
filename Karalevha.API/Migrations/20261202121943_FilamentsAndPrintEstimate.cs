using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Karalevha.API.Migrations
{
    /// <inheritdoc />
    public partial class FilamentsAndPrintEstimate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "EstimatedGrams",
                table: "MarketOrders",
                type: "numeric(10,1)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EstimatedPrice",
                table: "MarketOrders",
                type: "numeric(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FilamentId",
                table: "MarketOrders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FilamentLabel",
                table: "MarketOrders",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Infill",
                table: "MarketOrders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "VolumeCm3",
                table: "MarketOrders",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Filaments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Material = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ColorName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ColorHex = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    Density = table.Column<decimal>(type: "numeric(4,2)", nullable: false),
                    PricePerGram = table.Column<decimal>(type: "numeric(8,2)", nullable: false),
                    InStock = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Filaments", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MarketOrders_FilamentId",
                table: "MarketOrders",
                column: "FilamentId");

            migrationBuilder.AddForeignKey(
                name: "FK_MarketOrders_Filaments_FilamentId",
                table: "MarketOrders",
                column: "FilamentId",
                principalTable: "Filaments",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MarketOrders_Filaments_FilamentId",
                table: "MarketOrders");

            migrationBuilder.DropTable(
                name: "Filaments");

            migrationBuilder.DropIndex(
                name: "IX_MarketOrders_FilamentId",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "EstimatedGrams",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "EstimatedPrice",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "FilamentId",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "FilamentLabel",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "Infill",
                table: "MarketOrders");

            migrationBuilder.DropColumn(
                name: "VolumeCm3",
                table: "MarketOrders");
        }
    }
}
