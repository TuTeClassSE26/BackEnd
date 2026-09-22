using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddViolationIncidentReporting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CountedViolationId",
                table: "ExamViolations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RepresentativeType",
                table: "ExamViolations",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            // Preserve historical counted events; do not guess grouping for old raw receipts.
            migrationBuilder.Sql("""
                UPDATE "ExamViolations"
                SET "CountedViolationId" = "Id", "RepresentativeType" = "Type"
                WHERE "IsCounted" = true;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ExamViolations_CountedViolationId",
                table: "ExamViolations",
                column: "CountedViolationId");

            migrationBuilder.AddForeignKey(
                name: "FK_ExamViolations_ExamViolations_CountedViolationId",
                table: "ExamViolations",
                column: "CountedViolationId",
                principalTable: "ExamViolations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExamViolations_ExamViolations_CountedViolationId",
                table: "ExamViolations");

            migrationBuilder.DropIndex(
                name: "IX_ExamViolations_CountedViolationId",
                table: "ExamViolations");

            migrationBuilder.DropColumn(
                name: "CountedViolationId",
                table: "ExamViolations");

            migrationBuilder.DropColumn(
                name: "RepresentativeType",
                table: "ExamViolations");
        }
    }
}
