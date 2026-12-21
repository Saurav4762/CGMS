using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentRosterFaculty : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Faculty",
                table: "StudentRosterEntries",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Faculty",
                table: "StudentRosterEntries");
        }
    }
}
