using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAssignmentBankReuse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceAssignmentId",
                table: "Assignments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceQuestionId",
                table: "AssignmentQuestions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_SourceAssignmentId",
                table: "Assignments",
                column: "SourceAssignmentId",
                filter: "\"SourceAssignmentId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Assignments_Assignments_SourceAssignmentId",
                table: "Assignments",
                column: "SourceAssignmentId",
                principalTable: "Assignments",
                principalColumn: "AssignmentId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assignments_Assignments_SourceAssignmentId",
                table: "Assignments");

            migrationBuilder.DropIndex(
                name: "IX_Assignments_SourceAssignmentId",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "SourceAssignmentId",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "SourceQuestionId",
                table: "AssignmentQuestions");
        }
    }
}
