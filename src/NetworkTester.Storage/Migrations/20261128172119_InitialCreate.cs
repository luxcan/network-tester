using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NetworkTester.Storage.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Activity",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    EventText = table.Column<string>(type: "TEXT", nullable: false),
                    DevicesText = table.Column<string>(type: "TEXT", nullable: false),
                    StartedByText = table.Column<string>(type: "TEXT", nullable: false),
                    GrantedText = table.Column<string>(type: "TEXT", nullable: false),
                    VolumeBytes = table.Column<long>(type: "INTEGER", nullable: true),
                    OutcomeText = table.Column<string>(type: "TEXT", nullable: false),
                    OutcomeTone = table.Column<string>(type: "TEXT", nullable: false),
                    RunId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PeerId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Activity", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ClockChecks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    Server = table.Column<string>(type: "TEXT", nullable: false),
                    OffsetUs = table.Column<long>(type: "INTEGER", nullable: false),
                    BoundUs = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClockChecks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    IsLocal = table.Column<bool>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Hostname = table.Column<string>(type: "TEXT", nullable: false),
                    AdvertisedAddress = table.Column<string>(type: "TEXT", nullable: false),
                    LastResolvedAddress = table.Column<string>(type: "TEXT", nullable: true),
                    InterfaceAddress = table.Column<string>(type: "TEXT", nullable: true),
                    ControlPort = table.Column<int>(type: "INTEGER", nullable: true),
                    DataPort = table.Column<int>(type: "INTEGER", nullable: true),
                    FingerprintHex = table.Column<string>(type: "TEXT", nullable: true),
                    CertificateDer = table.Column<byte[]>(type: "BLOB", nullable: true),
                    AppVersion = table.Column<string>(type: "TEXT", nullable: true),
                    ProtocolVersion = table.Column<int>(type: "INTEGER", nullable: true),
                    PairedUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    PairedBy = table.Column<string>(type: "TEXT", nullable: true),
                    DialDirections = table.Column<int>(type: "INTEGER", nullable: false),
                    ViaNat = table.Column<bool>(type: "INTEGER", nullable: false),
                    AddressChangedUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    PreviousAddress = table.Column<string>(type: "TEXT", nullable: true),
                    RevokedUtcTicks = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Gaps",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PeerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    StartUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    EndUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    DeviceName = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Gaps", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LinkSettings",
                columns: table => new
                {
                    PeerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LinkSpeedMbps = table.Column<int>(type: "INTEGER", nullable: true),
                    MonitoringEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowThroughputFromPeer = table.Column<bool>(type: "INTEGER", nullable: false),
                    Metered = table.Column<bool>(type: "INTEGER", nullable: false),
                    MeteredReportedByWindows = table.Column<bool>(type: "INTEGER", nullable: false),
                    LastLightProfile = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LinkSettings", x => x.PeerId);
                });

            migrationBuilder.CreateTable(
                name: "Logs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    Level = table.Column<int>(type: "INTEGER", nullable: false),
                    Category = table.Column<string>(type: "TEXT", nullable: false),
                    EventId = table.Column<int>(type: "INTEGER", nullable: false),
                    Message = table.Column<string>(type: "TEXT", nullable: false),
                    Exception = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Logs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RevokedIdentities",
                columns: table => new
                {
                    FingerprintHex = table.Column<string>(type: "TEXT", nullable: false),
                    DeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevokedUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RevokedIdentities", x => x.FingerprintHex);
                });

            migrationBuilder.CreateTable(
                name: "Rollups",
                columns: table => new
                {
                    PeerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MinuteUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    Sent = table.Column<int>(type: "INTEGER", nullable: false),
                    Received = table.Column<int>(type: "INTEGER", nullable: false),
                    LostForward = table.Column<int>(type: "INTEGER", nullable: true),
                    LostReverse = table.Column<int>(type: "INTEGER", nullable: true),
                    MinUs = table.Column<long>(type: "INTEGER", nullable: true),
                    Histogram = table.Column<byte[]>(type: "BLOB", nullable: false),
                    JitterMeanUs = table.Column<long>(type: "INTEGER", nullable: true),
                    LongestGapMs = table.Column<int>(type: "INTEGER", nullable: false),
                    UnderLoad = table.Column<bool>(type: "INTEGER", nullable: false),
                    Label = table.Column<string>(type: "TEXT", nullable: true),
                    Resolution = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rollups", x => new { x.PeerId, x.MinuteUtcTicks });
                });

            migrationBuilder.CreateTable(
                name: "Runs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PeerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Profile = table.Column<string>(type: "TEXT", nullable: false),
                    IsInitiator = table.Column<bool>(type: "INTEGER", nullable: false),
                    SpecJson = table.Column<string>(type: "TEXT", nullable: false),
                    GrantedJson = table.Column<string>(type: "TEXT", nullable: false),
                    PlanJson = table.Column<string>(type: "TEXT", nullable: false),
                    ProtocolVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    OutcomeJson = table.Column<string>(type: "TEXT", nullable: false),
                    StartedUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    EndedUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    StartedByUser = table.Column<string>(type: "TEXT", nullable: false),
                    StartedByDevice = table.Column<string>(type: "TEXT", nullable: false),
                    SummaryJson = table.Column<string>(type: "TEXT", nullable: false),
                    BadgesJson = table.Column<string>(type: "TEXT", nullable: false),
                    FindingsJson = table.Column<string>(type: "TEXT", nullable: false),
                    ThresholdsJson = table.Column<string>(type: "TEXT", nullable: true),
                    VerdictJson = table.Column<string>(type: "TEXT", nullable: true),
                    PhasesJson = table.Column<string>(type: "TEXT", nullable: false),
                    Label = table.Column<string>(type: "TEXT", nullable: true),
                    Notes = table.Column<string>(type: "TEXT", nullable: true),
                    RttP50Us = table.Column<long>(type: "INTEGER", nullable: true),
                    LossPpm = table.Column<long>(type: "INTEGER", nullable: true),
                    JitterUs = table.Column<long>(type: "INTEGER", nullable: true),
                    ForwardMbps = table.Column<double>(type: "REAL", nullable: true),
                    ReverseMbps = table.Column<double>(type: "REAL", nullable: true),
                    TrustLevel = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Runs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RunSamples",
                columns: table => new
                {
                    RunId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    ChunkIndex = table.Column<int>(type: "INTEGER", nullable: false),
                    StartUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    EndUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    Count = table.Column<int>(type: "INTEGER", nullable: false),
                    Payload = table.Column<byte[]>(type: "BLOB", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RunSamples", x => new { x.RunId, x.Kind, x.ChunkIndex });
                });

            migrationBuilder.CreateTable(
                name: "Settings",
                columns: table => new
                {
                    Key = table.Column<string>(type: "TEXT", nullable: false),
                    Value = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settings", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "TimelineNotes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PeerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    EndUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    Text = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimelineNotes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Activity_PeerId_UtcTicks",
                table: "Activity",
                columns: new[] { "PeerId", "UtcTicks" });

            migrationBuilder.CreateIndex(
                name: "IX_Activity_UtcTicks",
                table: "Activity",
                column: "UtcTicks");

            migrationBuilder.CreateIndex(
                name: "IX_ClockChecks_AtUtcTicks",
                table: "ClockChecks",
                column: "AtUtcTicks");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_FingerprintHex",
                table: "Devices",
                column: "FingerprintHex",
                unique: true,
                filter: "\"RevokedUtcTicks\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_IsLocal",
                table: "Devices",
                column: "IsLocal");

            migrationBuilder.CreateIndex(
                name: "IX_Gaps_PeerId_StartUtcTicks",
                table: "Gaps",
                columns: new[] { "PeerId", "StartUtcTicks" });

            migrationBuilder.CreateIndex(
                name: "IX_Logs_UtcTicks",
                table: "Logs",
                column: "UtcTicks");

            migrationBuilder.CreateIndex(
                name: "IX_Runs_PeerId_StartedUtcTicks",
                table: "Runs",
                columns: new[] { "PeerId", "StartedUtcTicks" });

            migrationBuilder.CreateIndex(
                name: "IX_Runs_State",
                table: "Runs",
                column: "State");

            migrationBuilder.CreateIndex(
                name: "IX_RunSamples_EndUtcTicks",
                table: "RunSamples",
                column: "EndUtcTicks");

            migrationBuilder.CreateIndex(
                name: "IX_TimelineNotes_PeerId_AtUtcTicks",
                table: "TimelineNotes",
                columns: new[] { "PeerId", "AtUtcTicks" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Activity");

            migrationBuilder.DropTable(
                name: "ClockChecks");

            migrationBuilder.DropTable(
                name: "Devices");

            migrationBuilder.DropTable(
                name: "Gaps");

            migrationBuilder.DropTable(
                name: "LinkSettings");

            migrationBuilder.DropTable(
                name: "Logs");

            migrationBuilder.DropTable(
                name: "RevokedIdentities");

            migrationBuilder.DropTable(
                name: "Rollups");

            migrationBuilder.DropTable(
                name: "Runs");

            migrationBuilder.DropTable(
                name: "RunSamples");

            migrationBuilder.DropTable(
                name: "Settings");

            migrationBuilder.DropTable(
                name: "TimelineNotes");
        }
    }
}
