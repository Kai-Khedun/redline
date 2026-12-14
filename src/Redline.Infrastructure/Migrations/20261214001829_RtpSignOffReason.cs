using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Redline.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RtpSignOffReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "PhysioSignOffBy",
                table: "RtpCases",
                type: "character varying(96)",
                maxLength: 96,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "PerformanceSignOffBy",
                table: "RtpCases",
                type: "character varying(96)",
                maxLength: 96,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PerformancePlayerView",
                table: "RtpCases",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PerformanceSignOffNote",
                table: "RtpCases",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhysioPlayerView",
                table: "RtpCases",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhysioSignOffNote",
                table: "RtpCases",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PerformancePlayerView",
                table: "RtpCases");

            migrationBuilder.DropColumn(
                name: "PerformanceSignOffNote",
                table: "RtpCases");

            migrationBuilder.DropColumn(
                name: "PhysioPlayerView",
                table: "RtpCases");

            migrationBuilder.DropColumn(
                name: "PhysioSignOffNote",
                table: "RtpCases");

            migrationBuilder.AlterColumn<string>(
                name: "PhysioSignOffBy",
                table: "RtpCases",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(96)",
                oldMaxLength: 96,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "PerformanceSignOffBy",
                table: "RtpCases",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(96)",
                oldMaxLength: 96,
                oldNullable: true);
        }
    }
}
