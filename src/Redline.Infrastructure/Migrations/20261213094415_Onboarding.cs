using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Redline.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Onboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "CheckInReminder",
                table: "Athletes",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ConsentRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    ConsentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Version = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ResolvedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsentRequests", x => x.Id);
                    table.CheckConstraint("CK_ConsentRequest_Resolved", "(\"ResolvedUtc\" IS NULL AND \"Approved\" IS NULL) OR (\"ResolvedUtc\" IS NOT NULL AND \"Approved\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ConsentRequests_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HealthScreens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    CompletedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HealthScreens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HealthScreens_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OnboardingInvites",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    GuardianId = table.Column<int>(type: "integer", nullable: true),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevokedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnboardingInvites", x => x.Id);
                    table.CheckConstraint("CK_OnboardingInvite_Guardian", "(\"Kind\" = 'Guardian' AND \"GuardianId\" IS NOT NULL) OR (\"Kind\" = 'Athlete' AND \"GuardianId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_OnboardingInvites_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OnboardingInvites_Guardians_GuardianId",
                        column: x => x.GuardianId,
                        principalTable: "Guardians",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HealthScreenAnswers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    HealthScreenId = table.Column<int>(type: "integer", nullable: false),
                    QuestionKey = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    Answer = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HealthScreenAnswers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HealthScreenAnswers_HealthScreens_HealthScreenId",
                        column: x => x.HealthScreenId,
                        principalTable: "HealthScreens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReportedInjuries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    HealthScreenId = table.Column<int>(type: "integer", nullable: false),
                    BodyRegion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Side = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportedInjuries", x => x.Id);
                    table.CheckConstraint("CK_ReportedInjury_Year", "\"Year\" BETWEEN 1990 AND 2100");
                    table.ForeignKey(
                        name: "FK_ReportedInjuries_HealthScreens_HealthScreenId",
                        column: x => x.HealthScreenId,
                        principalTable: "HealthScreens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRequests_AthleteId_ConsentType_ResolvedUtc",
                table: "ConsentRequests",
                columns: new[] { "AthleteId", "ConsentType", "ResolvedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_HealthScreenAnswers_HealthScreenId",
                table: "HealthScreenAnswers",
                column: "HealthScreenId");

            migrationBuilder.CreateIndex(
                name: "IX_HealthScreens_AthleteId_CompletedUtc",
                table: "HealthScreens",
                columns: new[] { "AthleteId", "CompletedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingInvites_AthleteId_Kind",
                table: "OnboardingInvites",
                columns: new[] { "AthleteId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingInvites_GuardianId",
                table: "OnboardingInvites",
                column: "GuardianId");

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingInvites_TokenHash",
                table: "OnboardingInvites",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReportedInjuries_HealthScreenId",
                table: "ReportedInjuries",
                column: "HealthScreenId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsentRequests");

            migrationBuilder.DropTable(
                name: "HealthScreenAnswers");

            migrationBuilder.DropTable(
                name: "OnboardingInvites");

            migrationBuilder.DropTable(
                name: "ReportedInjuries");

            migrationBuilder.DropTable(
                name: "HealthScreens");

            migrationBuilder.DropColumn(
                name: "CheckInReminder",
                table: "Athletes");
        }
    }
}
