using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowDeadlineNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DeadlineDeliveries",
                columns: table => new
                {
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Occurrence = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    LastAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeadlineDeliveries", x => new { x.Kind, x.RecordId, x.Occurrence });
                });

            migrationBuilder.CreateTable(
                name: "WorkflowDeadlinePolicies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    ComplianceReminderDays = table.Column<int>(type: "integer", nullable: false),
                    AcknowledgmentHours = table.Column<int>(type: "integer", nullable: false),
                    ResolutionHours = table.Column<int>(type: "integer", nullable: false),
                    TimeZoneId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowDeadlinePolicies", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "WorkflowDeadlinePolicies",
                columns: new[] { "Id", "AcknowledgmentHours", "ComplianceReminderDays", "ResolutionHours", "TimeZoneId" },
                values: new object[] { 1, 24, 7, 168, "UTC" });

            migrationBuilder.CreateIndex(
                name: "IX_DeadlineDeliveries_LastAttemptAt",
                table: "DeadlineDeliveries",
                column: "LastAttemptAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeadlineDeliveries");

            migrationBuilder.DropTable(
                name: "WorkflowDeadlinePolicies");
        }
    }
}
