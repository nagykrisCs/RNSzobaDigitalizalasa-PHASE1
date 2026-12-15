using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ZeissFileWatcher.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Measurements",
                columns: table => new
                {
                    MeasurementId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DmcId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MachineNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PartsId = table.Column<int>(type: "int", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    ActualDurationSeconds = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequiresReview = table.Column<bool>(type: "bit", nullable: false),
                    ReviewReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Measurements", x => x.MeasurementId);
                    table.CheckConstraint("CK_Measurements_EndAfterStart", "[StartedAt] IS NULL OR [FinishedAt] IS NULL OR [FinishedAt] >= [StartedAt]");
                });

            migrationBuilder.CreateTable(
                name: "MeasurementEvents",
                columns: table => new
                {
                    EventId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MeasurementId = table.Column<int>(type: "int", nullable: true),
                    DmcId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MachineNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    RawTime = table.Column<TimeOnly>(type: "time(0)", nullable: false),
                    ResolvedDateTime = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    DateResolutionMethod = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    DateReferenceTime = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    DateDeviationSeconds = table.Column<int>(type: "int", nullable: true),
                    DateIsReliable = table.Column<bool>(type: "bit", nullable: false),
                    SourceFileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    SourceFilePath = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    FileFingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DetectedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ProcessingStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasurementEvents", x => x.EventId);
                    table.ForeignKey(
                        name: "FK_MeasurementEvents_Measurements_MeasurementId",
                        column: x => x.MeasurementId,
                        principalTable: "Measurements",
                        principalColumn: "MeasurementId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "FileProcessingLog",
                columns: table => new
                {
                    ProcessingId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SourceFileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    SourceFilePath = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    FileFingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DetectedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ErrorMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    MeasurementEventId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileProcessingLog", x => x.ProcessingId);
                    table.ForeignKey(
                        name: "FK_FileProcessingLog_MeasurementEvents_MeasurementEventId",
                        column: x => x.MeasurementEventId,
                        principalTable: "MeasurementEvents",
                        principalColumn: "EventId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FileProcessingLog_FileFingerprint",
                table: "FileProcessingLog",
                column: "FileFingerprint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FileProcessingLog_MeasurementEventId",
                table: "FileProcessingLog",
                column: "MeasurementEventId");

            migrationBuilder.CreateIndex(
                name: "IX_MeasurementEvents_DmcId_MachineNumber_EventType_ResolvedDateTime",
                table: "MeasurementEvents",
                columns: new[] { "DmcId", "MachineNumber", "EventType", "ResolvedDateTime" });

            migrationBuilder.CreateIndex(
                name: "IX_MeasurementEvents_MeasurementId",
                table: "MeasurementEvents",
                column: "MeasurementId");

            migrationBuilder.CreateIndex(
                name: "IX_MeasurementEvents_ProcessingStatus",
                table: "MeasurementEvents",
                column: "ProcessingStatus");

            migrationBuilder.CreateIndex(
                name: "IX_Measurements_DmcId_MachineNumber_FinishedAt",
                table: "Measurements",
                columns: new[] { "DmcId", "MachineNumber", "FinishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Measurements_DmcId_MachineNumber_StartedAt",
                table: "Measurements",
                columns: new[] { "DmcId", "MachineNumber", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Measurements_PartsId",
                table: "Measurements",
                column: "PartsId");

            migrationBuilder.CreateIndex(
                name: "IX_Measurements_Status_StartedAt",
                table: "Measurements",
                columns: new[] { "Status", "StartedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FileProcessingLog");

            migrationBuilder.DropTable(
                name: "MeasurementEvents");

            migrationBuilder.DropTable(
                name: "Measurements");
        }
    }
}
