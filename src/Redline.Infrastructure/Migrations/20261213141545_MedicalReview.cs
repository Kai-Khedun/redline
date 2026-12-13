using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Redline.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MedicalReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "MedicalClearedUtc",
                table: "HealthScreens",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MedicalReviewNeeded",
                table: "HealthScreens",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MedicalClearedUtc",
                table: "HealthScreens");

            migrationBuilder.DropColumn(
                name: "MedicalReviewNeeded",
                table: "HealthScreens");
        }
    }
}
