using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UseCollegeIssuedStudentIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StudentRosterEntries_StudentNumber",
                table: "StudentRosterEntries");

            migrationBuilder.Sql("""
                ALTER TABLE "StudentRosterEntries"
                ALTER COLUMN "StudentNumber" TYPE varchar(64) USING "StudentNumber"::text;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "StudentRosterEntries" WHERE "StudentNumber" !~ '^[1-9][0-9]{3}$') THEN
                        RAISE EXCEPTION 'Student IDs cannot be converted back to the four-digit format.';
                    END IF;
                END $$;
                ALTER TABLE "StudentRosterEntries"
                ALTER COLUMN "StudentNumber" TYPE integer USING "StudentNumber"::integer;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_StudentRosterEntries_StudentNumber",
                table: "StudentRosterEntries",
                sql: "\"StudentNumber\" BETWEEN 1000 AND 9999");
        }
    }
}
