using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStaffInvitationDepartment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "StaffInvitations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StaffInvitations_DepartmentId",
                table: "StaffInvitations",
                column: "DepartmentId");

            migrationBuilder.AddForeignKey(
                name: "FK_StaffInvitations_Departments_DepartmentId",
                table: "StaffInvitations",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StaffInvitations_Departments_DepartmentId",
                table: "StaffInvitations");

            migrationBuilder.DropIndex(
                name: "IX_StaffInvitations_DepartmentId",
                table: "StaffInvitations");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "StaffInvitations");
        }
    }
}
