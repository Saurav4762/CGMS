using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStaffInvitationRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RoleId",
                table: "StaffInvitations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StaffInvitations_RoleId",
                table: "StaffInvitations",
                column: "RoleId");

            migrationBuilder.AddForeignKey(
                name: "FK_StaffInvitations_Roles_RoleId",
                table: "StaffInvitations",
                column: "RoleId",
                principalTable: "Roles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StaffInvitations_Roles_RoleId",
                table: "StaffInvitations");

            migrationBuilder.DropIndex(
                name: "IX_StaffInvitations_RoleId",
                table: "StaffInvitations");

            migrationBuilder.DropColumn(
                name: "RoleId",
                table: "StaffInvitations");
        }
    }
}
