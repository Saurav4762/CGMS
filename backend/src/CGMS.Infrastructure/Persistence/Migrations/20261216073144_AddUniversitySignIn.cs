using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniversitySignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "UniversityIssuer",
                table: "Users",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UniversitySubject",
                table: "Users",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_UniversityIssuer_UniversitySubject",
                table: "Users",
                columns: new[] { "UniversityIssuer", "UniversitySubject" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_UniversityIssuer_UniversitySubject",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "UniversityIssuer",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "UniversitySubject",
                table: "Users");
        }
    }
}
