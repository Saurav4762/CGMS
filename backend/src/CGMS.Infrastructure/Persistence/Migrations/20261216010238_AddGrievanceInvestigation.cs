using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGrievanceInvestigation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GrievanceInvestigationNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GrievanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrievanceInvestigationNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GrievanceInvestigationNotes_Grievances_GrievanceId",
                        column: x => x.GrievanceId,
                        principalTable: "Grievances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GrievanceInvestigationNotes_Users_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GrievanceOutcomeProposals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GrievanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposedById = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrievanceOutcomeProposals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GrievanceOutcomeProposals_Grievances_GrievanceId",
                        column: x => x.GrievanceId,
                        principalTable: "Grievances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GrievanceOutcomeProposals_Users_ProposedById",
                        column: x => x.ProposedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GrievanceInvestigationNotes_AuthorId",
                table: "GrievanceInvestigationNotes",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_GrievanceInvestigationNotes_GrievanceId_CreatedAt",
                table: "GrievanceInvestigationNotes",
                columns: new[] { "GrievanceId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GrievanceOutcomeProposals_GrievanceId_SubmittedAt",
                table: "GrievanceOutcomeProposals",
                columns: new[] { "GrievanceId", "SubmittedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GrievanceOutcomeProposals_ProposedById",
                table: "GrievanceOutcomeProposals",
                column: "ProposedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GrievanceInvestigationNotes");

            migrationBuilder.DropTable(
                name: "GrievanceOutcomeProposals");
        }
    }
}
