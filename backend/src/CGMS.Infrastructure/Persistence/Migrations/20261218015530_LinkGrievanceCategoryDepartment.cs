using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LinkGrievanceCategoryDepartment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "GrievanceCategories",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_GrievanceCategories_DepartmentId",
                table: "GrievanceCategories",
                column: "DepartmentId");

            migrationBuilder.AddForeignKey(
                name: "FK_GrievanceCategories_Departments_DepartmentId",
                table: "GrievanceCategories",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GrievanceCategories_Departments_DepartmentId",
                table: "GrievanceCategories");

            migrationBuilder.DropIndex(
                name: "IX_GrievanceCategories_DepartmentId",
                table: "GrievanceCategories");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "GrievanceCategories");
        }
    }
}
