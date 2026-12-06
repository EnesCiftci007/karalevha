using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Karalevha.API.Migrations
{
    /// <inheritdoc />
    public partial class EventWorkshopChannels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ChannelId",
                table: "Events",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ChannelId",
                table: "Equipment",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_ChannelId_StartsAt",
                table: "Events",
                columns: new[] { "ChannelId", "StartsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_ChannelId",
                table: "Equipment",
                column: "ChannelId");

            migrationBuilder.AddForeignKey(
                name: "FK_Equipment_ObaChannels_ChannelId",
                table: "Equipment",
                column: "ChannelId",
                principalTable: "ObaChannels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Events_ObaChannels_ChannelId",
                table: "Events",
                column: "ChannelId",
                principalTable: "ObaChannels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Equipment_ObaChannels_ChannelId",
                table: "Equipment");

            migrationBuilder.DropForeignKey(
                name: "FK_Events_ObaChannels_ChannelId",
                table: "Events");

            migrationBuilder.DropIndex(
                name: "IX_Events_ChannelId_StartsAt",
                table: "Events");

            migrationBuilder.DropIndex(
                name: "IX_Equipment_ChannelId",
                table: "Equipment");

            migrationBuilder.DropColumn(
                name: "ChannelId",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "ChannelId",
                table: "Equipment");
        }
    }
}
