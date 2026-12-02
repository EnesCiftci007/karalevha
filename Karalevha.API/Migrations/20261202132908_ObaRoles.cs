using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Karalevha.API.Migrations
{
    /// <inheritdoc />
    public partial class ObaRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ObaRoles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObaId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    ManageChannels = table.Column<bool>(type: "boolean", nullable: false),
                    ManageMessages = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObaRoles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ObaRoles_Obalar_ObaId",
                        column: x => x.ObaId,
                        principalTable: "Obalar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ObaMemberRoles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ObaId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    RoleId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObaMemberRoles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ObaMemberRoles_ObaRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "ObaRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ObaMemberRoles_Obalar_ObaId",
                        column: x => x.ObaId,
                        principalTable: "Obalar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ObaMemberRoles_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ObaMemberRoles_ObaId_UserId",
                table: "ObaMemberRoles",
                columns: new[] { "ObaId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_ObaMemberRoles_RoleId_UserId",
                table: "ObaMemberRoles",
                columns: new[] { "RoleId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ObaMemberRoles_UserId",
                table: "ObaMemberRoles",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ObaRoles_ObaId_Name",
                table: "ObaRoles",
                columns: new[] { "ObaId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ObaMemberRoles");

            migrationBuilder.DropTable(
                name: "ObaRoles");
        }
    }
}
