using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Karalevha.API.Migrations
{
    /// <inheritdoc />
    public partial class ObaChannelTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "TableColumns",
                table: "ObaChannels",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.CreateTable(
                name: "ObaAnnouncements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ChannelId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Content = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    IsPinned = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObaAnnouncements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ObaAnnouncements_ObaChannels_ChannelId",
                        column: x => x.ChannelId,
                        principalTable: "ObaChannels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ObaAnnouncements_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ObaBoardCards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ChannelId = table.Column<int>(type: "integer", nullable: false),
                    Column = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Tag = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    AssigneeId = table.Column<int>(type: "integer", nullable: true),
                    Position = table.Column<double>(type: "double precision", nullable: false),
                    CreatedById = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObaBoardCards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ObaBoardCards_ObaChannels_ChannelId",
                        column: x => x.ChannelId,
                        principalTable: "ObaChannels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ObaBoardCards_Users_AssigneeId",
                        column: x => x.AssigneeId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ObaBoardCards_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ObaTableRows",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ChannelId = table.Column<int>(type: "integer", nullable: false),
                    Cells = table.Column<List<string>>(type: "text[]", nullable: false),
                    Position = table.Column<double>(type: "double precision", nullable: false),
                    UpdatedById = table.Column<int>(type: "integer", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObaTableRows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ObaTableRows_ObaChannels_ChannelId",
                        column: x => x.ChannelId,
                        principalTable: "ObaChannels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ObaTableRows_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ObaAnnouncements_ChannelId_IsPinned_CreatedAt",
                table: "ObaAnnouncements",
                columns: new[] { "ChannelId", "IsPinned", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ObaAnnouncements_UserId",
                table: "ObaAnnouncements",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ObaBoardCards_AssigneeId",
                table: "ObaBoardCards",
                column: "AssigneeId");

            migrationBuilder.CreateIndex(
                name: "IX_ObaBoardCards_ChannelId_Column_Position",
                table: "ObaBoardCards",
                columns: new[] { "ChannelId", "Column", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_ObaBoardCards_CreatedById",
                table: "ObaBoardCards",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ObaTableRows_ChannelId_Position",
                table: "ObaTableRows",
                columns: new[] { "ChannelId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_ObaTableRows_UpdatedById",
                table: "ObaTableRows",
                column: "UpdatedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ObaAnnouncements");

            migrationBuilder.DropTable(
                name: "ObaBoardCards");

            migrationBuilder.DropTable(
                name: "ObaTableRows");

            migrationBuilder.DropColumn(
                name: "TableColumns",
                table: "ObaChannels");
        }
    }
}
