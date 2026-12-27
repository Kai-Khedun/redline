using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Redline.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LiveTrackers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KeyHash",
                table: "Devices",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_KeyHash",
                table: "Devices",
                column: "KeyHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Devices_KeyHash",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "KeyHash",
                table: "Devices");
        }
    }
}
