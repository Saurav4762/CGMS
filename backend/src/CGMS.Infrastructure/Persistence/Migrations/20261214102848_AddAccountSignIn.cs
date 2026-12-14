using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NormalizedEmail",
                table: "Users",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PasswordHash",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_NormalizedEmail",
                table: "Users",
                column: "NormalizedEmail",
                unique: true);

            migrationBuilder.Sql(
                """
                INSERT INTO "Roles" ("Id", "Name") VALUES
                    ('8edd7f59-b7ff-4fd6-91bc-095cce269101', 'Filer'),
                    ('8edd7f59-b7ff-4fd6-91bc-095cce269102', 'GrievanceIntakeOfficer'),
                    ('8edd7f59-b7ff-4fd6-91bc-095cce269103', 'CaseOfficer'),
                    ('8edd7f59-b7ff-4fd6-91bc-095cce269104', 'GrievanceReviewer'),
                    ('8edd7f59-b7ff-4fd6-91bc-095cce269105', 'ComplianceOwner'),
                    ('8edd7f59-b7ff-4fd6-91bc-095cce269106', 'ComplianceManager'),
                    ('8edd7f59-b7ff-4fd6-91bc-095cce269107', 'SystemAdministrator'),
                    ('8edd7f59-b7ff-4fd6-91bc-095cce269108', 'Auditor')
                ON CONFLICT ("Name") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Retain roles with existing grants because both tables predate this migration.
            migrationBuilder.Sql(
                """
                DELETE FROM "Roles" AS role
                WHERE role."Id" IN (
                    '8edd7f59-b7ff-4fd6-91bc-095cce269101', '8edd7f59-b7ff-4fd6-91bc-095cce269102',
                    '8edd7f59-b7ff-4fd6-91bc-095cce269103', '8edd7f59-b7ff-4fd6-91bc-095cce269104',
                    '8edd7f59-b7ff-4fd6-91bc-095cce269105', '8edd7f59-b7ff-4fd6-91bc-095cce269106',
                    '8edd7f59-b7ff-4fd6-91bc-095cce269107', '8edd7f59-b7ff-4fd6-91bc-095cce269108')
                AND NOT EXISTS (SELECT 1 FROM "UserRoles" AS grant_row WHERE grant_row."RoleId" = role."Id");
                """);

            migrationBuilder.DropIndex(
                name: "IX_Users_NormalizedEmail",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "NormalizedEmail",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PasswordHash",
                table: "Users");
        }
    }
}
