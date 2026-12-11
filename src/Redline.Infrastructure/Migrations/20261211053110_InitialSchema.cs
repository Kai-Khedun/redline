using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Redline.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuditLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Actor = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: false),
                    Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Action = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    Entity = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    EntityId = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    TimestampUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Clubs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Crest = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Sport = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clubs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SeedRuns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Seed = table.Column<int>(type: "integer", nullable: false),
                    Weeks = table.Column<int>(type: "integer", nullable: false),
                    FirstDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AsOfDate = table.Column<DateOnly>(type: "date", nullable: false),
                    GeneratorVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SeededAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsSynthetic = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeedRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Squads",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClubId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Season = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Squads", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Squads_Clubs_ClubId",
                        column: x => x.ClubId,
                        principalTable: "Clubs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Athletes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SquadId = table.Column<int>(type: "integer", nullable: false),
                    FirstName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Position = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    PositionLabel = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: false),
                    DominantFoot = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    HeightCm = table.Column<double>(type: "double precision", nullable: false),
                    MassKg = table.Column<double>(type: "double precision", nullable: false),
                    ShirtNumber = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    JoinedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    IsSynthetic = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Athletes", x => x.Id);
                    table.CheckConstraint("CK_Athlete_HeightCm", "\"HeightCm\" BETWEEN 120 AND 230");
                    table.CheckConstraint("CK_Athlete_MassKg", "\"MassKg\" BETWEEN 35 AND 150");
                    table.CheckConstraint("CK_Athlete_ShirtNumber", "\"ShirtNumber\" BETWEEN 1 AND 99");
                    table.ForeignKey(
                        name: "FK_Athletes_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Sessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SquadId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MatchDayCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Title = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: false),
                    PlannedDurationMin = table.Column<int>(type: "integer", nullable: false),
                    Opponent = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sessions_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ThresholdConfigs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SquadId = table.Column<int>(type: "integer", nullable: false),
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ThresholdConfigs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ThresholdConfigs_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BaselineTests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    TestType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: true),
                    Unit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    TestedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Notes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BaselineTests", x => x.Id);
                    table.CheckConstraint("CK_BaselineTest_ValueState", "(\"State\" = 'Completed' AND \"Value\" IS NOT NULL) OR (\"State\" = 'Scheduled' AND \"Value\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_BaselineTests_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CmjTests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    JumpHeightCm = table.Column<double>(type: "double precision", nullable: false),
                    RsiMod = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CmjTests", x => x.Id);
                    table.CheckConstraint("CK_Cmj_JumpHeightCm", "\"JumpHeightCm\" > 0 AND \"JumpHeightCm\" < 100");
                    table.CheckConstraint("CK_Cmj_RsiMod", "\"RsiMod\" IS NULL OR (\"RsiMod\" > 0 AND \"RsiMod\" < 2)");
                    table.ForeignKey(
                        name: "FK_CmjTests_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Serial = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    AthleteId = table.Column<int>(type: "integer", nullable: true),
                    PairedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Devices_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "GrowthMeasurements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    StandingHeightCm = table.Column<double>(type: "double precision", nullable: false),
                    Source = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: true),
                    RecordedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrowthMeasurements", x => x.Id);
                    table.CheckConstraint("CK_Growth_HeightCm", "\"StandingHeightCm\" BETWEEN 100 AND 230");
                    table.ForeignKey(
                        name: "FK_GrowthMeasurements_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Guardians",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Relationship = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Guardians", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Guardians_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HrvReadings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    RmssdMs = table.Column<double>(type: "double precision", nullable: false),
                    LnRmssd = table.Column<double>(type: "double precision", nullable: false, computedColumnSql: "ln(\"RmssdMs\")", stored: true),
                    RestingHr = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HrvReadings", x => x.Id);
                    table.CheckConstraint("CK_Hrv_RestingHr", "\"RestingHr\" IS NULL OR \"RestingHr\" BETWEEN 25 AND 120");
                    table.CheckConstraint("CK_Hrv_RmssdMs", "\"RmssdMs\" > 0 AND \"RmssdMs\" < 400");
                    table.ForeignKey(
                        name: "FK_HrvReadings_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Injuries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    DateOfInjury = table.Column<DateOnly>(type: "date", nullable: false),
                    BodyRegion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: false),
                    Severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Mechanism = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ExpectedReturn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Injuries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Injuries_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OnboardingProgress",
                columns: table => new
                {
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    Step = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    UpdatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnboardingProgress", x => new { x.AthleteId, x.Step });
                    table.ForeignKey(
                        name: "FK_OnboardingProgress_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlannedSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SquadId = table.Column<int>(type: "integer", nullable: false),
                    AthleteId = table.Column<int>(type: "integer", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    TemplateKey = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    ExpectedSrpe = table.Column<int>(type: "integer", nullable: false),
                    ExpectedHsrM = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlannedSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlannedSessions_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PlannedSessions_Squads_SquadId",
                        column: x => x.SquadId,
                        principalTable: "Squads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WellnessEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Scale = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Fatigue = table.Column<int>(type: "integer", nullable: false),
                    Sleep = table.Column<int>(type: "integer", nullable: false),
                    Soreness = table.Column<int>(type: "integer", nullable: false),
                    Stress = table.Column<int>(type: "integer", nullable: false),
                    Mood = table.Column<int>(type: "integer", nullable: false),
                    SleepHours = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WellnessEntries", x => x.Id);
                    table.CheckConstraint("CK_Wellness_Fatigue", "\"Fatigue\" BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_Wellness_Mood", "\"Mood\" BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_Wellness_Sleep", "\"Sleep\" BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_Wellness_SleepHours", "\"SleepHours\" IS NULL OR \"SleepHours\" BETWEEN 0 AND 16");
                    table.CheckConstraint("CK_Wellness_Soreness", "\"Soreness\" BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_Wellness_Stress", "\"Stress\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_WellnessEntries_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GpsSummaries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SessionId = table.Column<int>(type: "integer", nullable: false),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    TotalDistanceM = table.Column<double>(type: "double precision", nullable: false),
                    HsrDistanceM = table.Column<double>(type: "double precision", nullable: false),
                    SprintDistanceM = table.Column<double>(type: "double precision", nullable: false),
                    Accels = table.Column<int>(type: "integer", nullable: false),
                    Decels = table.Column<int>(type: "integer", nullable: false),
                    MaxSpeedMs = table.Column<double>(type: "double precision", nullable: false),
                    PlayerLoad = table.Column<double>(type: "double precision", nullable: true),
                    SampleRateHz = table.Column<double>(type: "double precision", nullable: false),
                    MinEffortDurationS = table.Column<double>(type: "double precision", nullable: false),
                    SprintMinEffortDurationS = table.Column<double>(type: "double precision", nullable: false),
                    AccelMinDurationS = table.Column<double>(type: "double precision", nullable: false),
                    HsrThresholdMs = table.Column<double>(type: "double precision", nullable: false),
                    SprintThresholdMs = table.Column<double>(type: "double precision", nullable: false),
                    AccelThresholdMs2 = table.Column<double>(type: "double precision", nullable: false),
                    DecelThresholdMs2 = table.Column<double>(type: "double precision", nullable: false),
                    DataQuality = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GpsSummaries", x => x.Id);
                    table.CheckConstraint("CK_Gps_Counts", "\"Accels\" >= 0 AND \"Decels\" >= 0");
                    table.CheckConstraint("CK_Gps_Distances", "\"TotalDistanceM\" >= 0 AND \"HsrDistanceM\" >= 0 AND \"SprintDistanceM\" >= 0 AND \"HsrDistanceM\" + \"SprintDistanceM\" <= \"TotalDistanceM\"");
                    table.CheckConstraint("CK_Gps_MaxSpeedMs", "\"MaxSpeedMs\" >= 0 AND \"MaxSpeedMs\" < 12");
                    table.CheckConstraint("CK_Gps_SampleRate", "\"SampleRateHz\" > 0");
                    table.ForeignKey(
                        name: "FK_GpsSummaries_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GpsSummaries_Sessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "Sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SessionParticipations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SessionId = table.Column<int>(type: "integer", nullable: false),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    DurationMin = table.Column<int>(type: "integer", nullable: false),
                    Rpe = table.Column<int>(type: "integer", nullable: true),
                    SrpeLoad = table.Column<int>(type: "integer", nullable: true, computedColumnSql: "\"Rpe\" * \"DurationMin\"", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionParticipations", x => x.Id);
                    table.CheckConstraint("CK_Participation_DurationMin", "\"DurationMin\" BETWEEN 1 AND 240");
                    table.CheckConstraint("CK_Participation_Rpe", "\"Rpe\" IS NULL OR \"Rpe\" BETWEEN 0 AND 10");
                    table.ForeignKey(
                        name: "FK_SessionParticipations_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SessionParticipations_Sessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "Sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrackingDatasets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SessionId = table.Column<int>(type: "integer", nullable: false),
                    Source = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    FilePath = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    FrameRateHz = table.Column<double>(type: "double precision", nullable: false),
                    PitchLengthM = table.Column<double>(type: "double precision", nullable: false),
                    PitchWidthM = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackingDatasets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackingDatasets_Sessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "Sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ConsentRecords",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AthleteId = table.Column<int>(type: "integer", nullable: false),
                    ConsentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Granted = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TimestampUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    GivenBy = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    GuardianId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsentRecords", x => x.Id);
                    table.CheckConstraint("CK_ConsentRecord_Guardian", "(\"GivenBy\" = 'Guardian' AND \"GuardianId\" IS NOT NULL) OR (\"GivenBy\" = 'Self' AND \"GuardianId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_ConsentRecords_Athletes_AthleteId",
                        column: x => x.AthleteId,
                        principalTable: "Athletes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ConsentRecords_Guardians_GuardianId",
                        column: x => x.GuardianId,
                        principalTable: "Guardians",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RtpCases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    InjuryId = table.Column<int>(type: "integer", nullable: false),
                    Stage = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    StageEnteredOn = table.Column<DateOnly>(type: "date", nullable: false),
                    PhysioSignOffBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PhysioSignOffUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PerformanceSignOffBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PerformanceSignOffUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RtpCases", x => x.Id);
                    table.CheckConstraint("CK_RtpCase_SharedSignOff", "\"Stage\" <> 'ReturnToPerformance' OR (\"PhysioSignOffUtc\" IS NOT NULL AND \"PerformanceSignOffUtc\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_RtpCases_Injuries_InjuryId",
                        column: x => x.InjuryId,
                        principalTable: "Injuries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RtpCriteria",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RtpCaseId = table.Column<int>(type: "integer", nullable: false),
                    Metric = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    Operator = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Target = table.Column<double>(type: "double precision", nullable: false),
                    CurrentValue = table.Column<double>(type: "double precision", nullable: true),
                    Met = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RtpCriteria", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RtpCriteria_RtpCases_RtpCaseId",
                        column: x => x.RtpCaseId,
                        principalTable: "RtpCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Athletes_SquadId_ShirtNumber",
                table: "Athletes",
                columns: new[] { "SquadId", "ShirtNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_TimestampUtc",
                table: "AuditLogs",
                column: "TimestampUtc");

            migrationBuilder.CreateIndex(
                name: "IX_BaselineTests_AthleteId_TestType_TestedOn",
                table: "BaselineTests",
                columns: new[] { "AthleteId", "TestType", "TestedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_CmjTests_AthleteId_Date",
                table: "CmjTests",
                columns: new[] { "AthleteId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_AthleteId_ConsentType_TimestampUtc",
                table: "ConsentRecords",
                columns: new[] { "AthleteId", "ConsentType", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentRecords_GuardianId",
                table: "ConsentRecords",
                column: "GuardianId");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_AthleteId",
                table: "Devices",
                column: "AthleteId");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_Serial",
                table: "Devices",
                column: "Serial",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GpsSummaries_AthleteId",
                table: "GpsSummaries",
                column: "AthleteId");

            migrationBuilder.CreateIndex(
                name: "IX_GpsSummaries_SessionId_AthleteId",
                table: "GpsSummaries",
                columns: new[] { "SessionId", "AthleteId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GrowthMeasurements_AthleteId_Date",
                table: "GrowthMeasurements",
                columns: new[] { "AthleteId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_Guardians_AthleteId",
                table: "Guardians",
                column: "AthleteId");

            migrationBuilder.CreateIndex(
                name: "IX_HrvReadings_AthleteId_Date",
                table: "HrvReadings",
                columns: new[] { "AthleteId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Injuries_AthleteId",
                table: "Injuries",
                column: "AthleteId");

            migrationBuilder.CreateIndex(
                name: "IX_PlannedSessions_AthleteId",
                table: "PlannedSessions",
                column: "AthleteId");

            migrationBuilder.CreateIndex(
                name: "IX_PlannedSessions_SquadId_Date",
                table: "PlannedSessions",
                columns: new[] { "SquadId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_RtpCases_InjuryId",
                table: "RtpCases",
                column: "InjuryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RtpCriteria_RtpCaseId",
                table: "RtpCriteria",
                column: "RtpCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionParticipations_AthleteId",
                table: "SessionParticipations",
                column: "AthleteId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionParticipations_SessionId_AthleteId",
                table: "SessionParticipations",
                columns: new[] { "SessionId", "AthleteId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_SquadId_Date",
                table: "Sessions",
                columns: new[] { "SquadId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_Squads_ClubId",
                table: "Squads",
                column: "ClubId");

            migrationBuilder.CreateIndex(
                name: "IX_ThresholdConfigs_SquadId_Key",
                table: "ThresholdConfigs",
                columns: new[] { "SquadId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackingDatasets_SessionId",
                table: "TrackingDatasets",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_WellnessEntries_AthleteId_Date",
                table: "WellnessEntries",
                columns: new[] { "AthleteId", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditLogs");

            migrationBuilder.DropTable(
                name: "BaselineTests");

            migrationBuilder.DropTable(
                name: "CmjTests");

            migrationBuilder.DropTable(
                name: "ConsentRecords");

            migrationBuilder.DropTable(
                name: "Devices");

            migrationBuilder.DropTable(
                name: "GpsSummaries");

            migrationBuilder.DropTable(
                name: "GrowthMeasurements");

            migrationBuilder.DropTable(
                name: "HrvReadings");

            migrationBuilder.DropTable(
                name: "OnboardingProgress");

            migrationBuilder.DropTable(
                name: "PlannedSessions");

            migrationBuilder.DropTable(
                name: "RtpCriteria");

            migrationBuilder.DropTable(
                name: "SeedRuns");

            migrationBuilder.DropTable(
                name: "SessionParticipations");

            migrationBuilder.DropTable(
                name: "ThresholdConfigs");

            migrationBuilder.DropTable(
                name: "TrackingDatasets");

            migrationBuilder.DropTable(
                name: "WellnessEntries");

            migrationBuilder.DropTable(
                name: "Guardians");

            migrationBuilder.DropTable(
                name: "RtpCases");

            migrationBuilder.DropTable(
                name: "Sessions");

            migrationBuilder.DropTable(
                name: "Injuries");

            migrationBuilder.DropTable(
                name: "Athletes");

            migrationBuilder.DropTable(
                name: "Squads");

            migrationBuilder.DropTable(
                name: "Clubs");
        }
    }
}
