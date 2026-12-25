using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentRosterGrievances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "FilerId",
                table: "Grievances",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "StudentRosterEntryId",
                table: "Grievances",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StudentRosterEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentNumber = table.Column<int>(type: "integer", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    CodeRequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CodeHash = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    FailedAttempts = table.Column<int>(type: "integer", nullable: false),
                    VerificationVersion = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentRosterEntries", x => x.Id);
                    table.CheckConstraint("CK_StudentRosterEntries_StudentNumber", "\"StudentNumber\" BETWEEN 1000 AND 9999");
                    table.ForeignKey(
                        name: "FK_StudentRosterEntries_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Grievances_StudentRosterEntryId",
                table: "Grievances",
                column: "StudentRosterEntryId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Grievances_OneFiler",
                table: "Grievances",
                sql: "num_nonnulls(\"FilerId\", \"StudentRosterEntryId\") = 1");

            migrationBuilder.CreateIndex(
                name: "IX_StudentRosterEntries_DepartmentId",
                table: "StudentRosterEntries",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentRosterEntries_NormalizedEmail",
                table: "StudentRosterEntries",
                column: "NormalizedEmail",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentRosterEntries_StudentNumber",
                table: "StudentRosterEntries",
                column: "StudentNumber",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Grievances_StudentRosterEntries_StudentRosterEntryId",
                table: "Grievances",
                column: "StudentRosterEntryId",
                principalTable: "StudentRosterEntries",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Grievances_StudentRosterEntries_StudentRosterEntryId",
                table: "Grievances");

            migrationBuilder.DropTable(
                name: "StudentRosterEntries");

            migrationBuilder.DropIndex(
                name: "IX_Grievances_StudentRosterEntryId",
                table: "Grievances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Grievances_OneFiler",
                table: "Grievances");

            migrationBuilder.DropColumn(
                name: "StudentRosterEntryId",
                table: "Grievances");

            migrationBuilder.AlterColumn<Guid>(
                name: "FilerId",
                table: "Grievances",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
