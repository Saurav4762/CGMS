using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CGMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGrievanceClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GrievanceOutcomePublications",
                columns: table => new
                {
                    GrievanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    SharedById = table.Column<Guid>(type: "uuid", nullable: false),
                    Message = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    SharedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrievanceOutcomePublications", x => x.GrievanceId);
                    table.ForeignKey(
                        name: "FK_GrievanceOutcomePublications_GrievanceOutcomeReviews_Review~",
                        column: x => x.ReviewId,
                        principalTable: "GrievanceOutcomeReviews",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GrievanceOutcomePublications_Grievances_GrievanceId",
                        column: x => x.GrievanceId,
                        principalTable: "Grievances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GrievanceOutcomePublications_Users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GrievanceOutcomePublications_Users_SharedById",
                        column: x => x.SharedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GrievanceOutcomePublications_ClosedById",
                table: "GrievanceOutcomePublications",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_GrievanceOutcomePublications_ReviewId",
                table: "GrievanceOutcomePublications",
                column: "ReviewId");

            migrationBuilder.CreateIndex(
                name: "IX_GrievanceOutcomePublications_SharedById",
                table: "GrievanceOutcomePublications",
                column: "SharedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GrievanceOutcomePublications");
        }
    }
}
