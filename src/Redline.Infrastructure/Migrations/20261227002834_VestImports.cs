using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Redline.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class VestImports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "VestImportId",
                table: "SessionParticipations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VestImportId",
                table: "GpsSummaries",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "VestImports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SessionId = table.Column<int>(type: "integer", nullable: false),
                    CreatedSession = table.Column<bool>(type: "boolean", nullable: false),
                    ImportedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ImportedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VestImports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VestImports_Sessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "Sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SessionParticipations_VestImportId",
                table: "SessionParticipations",
                column: "VestImportId");

            migrationBuilder.CreateIndex(
                name: "IX_GpsSummaries_VestImportId",
                table: "GpsSummaries",
                column: "VestImportId");

            migrationBuilder.CreateIndex(
                name: "IX_VestImports_SessionId",
                table: "VestImports",
                column: "SessionId");

            migrationBuilder.AddForeignKey(
                name: "FK_GpsSummaries_VestImports_VestImportId",
                table: "GpsSummaries",
                column: "VestImportId",
                principalTable: "VestImports",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_SessionParticipations_VestImports_VestImportId",
                table: "SessionParticipations",
                column: "VestImportId",
                principalTable: "VestImports",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GpsSummaries_VestImports_VestImportId",
                table: "GpsSummaries");

            migrationBuilder.DropForeignKey(
                name: "FK_SessionParticipations_VestImports_VestImportId",
                table: "SessionParticipations");

            migrationBuilder.DropTable(
                name: "VestImports");

            migrationBuilder.DropIndex(
                name: "IX_SessionParticipations_VestImportId",
                table: "SessionParticipations");

            migrationBuilder.DropIndex(
                name: "IX_GpsSummaries_VestImportId",
                table: "GpsSummaries");

            migrationBuilder.DropColumn(
                name: "VestImportId",
                table: "SessionParticipations");

            migrationBuilder.DropColumn(
                name: "VestImportId",
                table: "GpsSummaries");
        }
    }
}
