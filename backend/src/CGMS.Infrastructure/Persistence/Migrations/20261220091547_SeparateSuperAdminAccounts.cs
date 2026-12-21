using System;
using CGMS.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeparateSuperAdminAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SuperAdminAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SuperAdminAccounts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SuperAdminAccounts_NormalizedEmail",
                table: "SuperAdminAccounts",
                column: "NormalizedEmail",
                unique: true);

            migrationBuilder.Sql(SuperAdminAccountMigration.MoveToSeparateTable);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SuperAdminAccountMigration.RestoreCollegeTable);

            migrationBuilder.DropTable(
                name: "SuperAdminAccounts");
        }
    }
}
