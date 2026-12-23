using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddExamImportDay2Workflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssignmentId",
                table: "ExamImportJobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConcurrencyToken",
                table: "AssignmentAttempts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAt",
                table: "AssignmentAttempts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ExamImportQuestionCorrections",
                columns: table => new
                {
                    CorrectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    QuestionType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    OrderIndex = table.Column<int>(type: "integer", nullable: false),
                    ChoicesJson = table.Column<string>(type: "text", nullable: false),
                    Explanation = table.Column<string>(type: "text", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamImportQuestionCorrections", x => x.CorrectionId);
                    table.ForeignKey(
                        name: "FK_ExamImportQuestionCorrections_ExamImportJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "ExamImportJobs",
                        principalColumn: "JobId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_ExamImportJobs_AssignmentId",
                table: "ExamImportJobs",
                column: "AssignmentId",
                unique: true,
                filter: "\"AssignmentId\" IS NOT NULL AND \"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "UX_AssignmentAttempts_Active_AssignmentId_StudentId",
                table: "AssignmentAttempts",
                columns: new[] { "AssignmentId", "StudentId" },
                unique: true,
                filter: "\"IsDeleted\" = false AND \"Status\" = 'InProgress'");

            migrationBuilder.CreateIndex(
                name: "IX_ExamImportQuestionCorrections_JobId_QuestionId",
                table: "ExamImportQuestionCorrections",
                columns: new[] { "JobId", "QuestionId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ExamImportJobs_Assignments_AssignmentId",
                table: "ExamImportJobs",
                column: "AssignmentId",
                principalTable: "Assignments",
                principalColumn: "AssignmentId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExamImportJobs_Assignments_AssignmentId",
                table: "ExamImportJobs");

            migrationBuilder.DropTable(
                name: "ExamImportQuestionCorrections");

            migrationBuilder.DropIndex(
                name: "UX_ExamImportJobs_AssignmentId",
                table: "ExamImportJobs");

            migrationBuilder.DropIndex(
                name: "UX_AssignmentAttempts_Active_AssignmentId_StudentId",
                table: "AssignmentAttempts");

            migrationBuilder.DropColumn(
                name: "AssignmentId",
                table: "ExamImportJobs");

            migrationBuilder.DropColumn(
                name: "ConcurrencyToken",
                table: "AssignmentAttempts");

            migrationBuilder.DropColumn(
                name: "ExpiresAt",
                table: "AssignmentAttempts");

        }
    }
}
