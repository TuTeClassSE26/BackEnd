using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQuestionCurriculumTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CognitiveLevel",
                table: "ExamImportQuestionCorrections",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CurriculumNodeId",
                table: "ExamImportQuestionCorrections",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TagConfidence",
                table: "ExamImportQuestionCorrections",
                type: "numeric(4,3)",
                precision: 4,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TagConfirmed",
                table: "ExamImportQuestionCorrections",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TagSource",
                table: "ExamImportQuestionCorrections",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuestionPlanJson",
                table: "ExamImportJobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaggingWarning",
                table: "ExamImportJobs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TextbookSeriesId",
                table: "ExamImportJobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CognitiveLevel",
                table: "AssignmentQuestions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CurriculumNodeId",
                table: "AssignmentQuestions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TagConfidence",
                table: "AssignmentQuestions",
                type: "numeric(4,3)",
                precision: 4,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TagConfirmed",
                table: "AssignmentQuestions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TagSource",
                table: "AssignmentQuestions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExamImportQuestionCorrections_CurriculumNodeId",
                table: "ExamImportQuestionCorrections",
                column: "CurriculumNodeId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamImportJobs_TextbookSeriesId",
                table: "ExamImportJobs",
                column: "TextbookSeriesId");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentQuestions_CurriculumNodeId",
                table: "AssignmentQuestions",
                column: "CurriculumNodeId");

            migrationBuilder.AddForeignKey(
                name: "FK_AssignmentQuestions_CurriculumNodes_CurriculumNodeId",
                table: "AssignmentQuestions",
                column: "CurriculumNodeId",
                principalTable: "CurriculumNodes",
                principalColumn: "CurriculumNodeId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ExamImportJobs_TextbookSeries_TextbookSeriesId",
                table: "ExamImportJobs",
                column: "TextbookSeriesId",
                principalTable: "TextbookSeries",
                principalColumn: "TextbookSeriesId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ExamImportQuestionCorrections_CurriculumNodes_CurriculumNod~",
                table: "ExamImportQuestionCorrections",
                column: "CurriculumNodeId",
                principalTable: "CurriculumNodes",
                principalColumn: "CurriculumNodeId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssignmentQuestions_CurriculumNodes_CurriculumNodeId",
                table: "AssignmentQuestions");

            migrationBuilder.DropForeignKey(
                name: "FK_ExamImportJobs_TextbookSeries_TextbookSeriesId",
                table: "ExamImportJobs");

            migrationBuilder.DropForeignKey(
                name: "FK_ExamImportQuestionCorrections_CurriculumNodes_CurriculumNod~",
                table: "ExamImportQuestionCorrections");

            migrationBuilder.DropIndex(
                name: "IX_ExamImportQuestionCorrections_CurriculumNodeId",
                table: "ExamImportQuestionCorrections");

            migrationBuilder.DropIndex(
                name: "IX_ExamImportJobs_TextbookSeriesId",
                table: "ExamImportJobs");

            migrationBuilder.DropIndex(
                name: "IX_AssignmentQuestions_CurriculumNodeId",
                table: "AssignmentQuestions");

            migrationBuilder.DropColumn(
                name: "CognitiveLevel",
                table: "ExamImportQuestionCorrections");

            migrationBuilder.DropColumn(
                name: "CurriculumNodeId",
                table: "ExamImportQuestionCorrections");

            migrationBuilder.DropColumn(
                name: "TagConfidence",
                table: "ExamImportQuestionCorrections");

            migrationBuilder.DropColumn(
                name: "TagConfirmed",
                table: "ExamImportQuestionCorrections");

            migrationBuilder.DropColumn(
                name: "TagSource",
                table: "ExamImportQuestionCorrections");

            migrationBuilder.DropColumn(
                name: "QuestionPlanJson",
                table: "ExamImportJobs");

            migrationBuilder.DropColumn(
                name: "TaggingWarning",
                table: "ExamImportJobs");

            migrationBuilder.DropColumn(
                name: "TextbookSeriesId",
                table: "ExamImportJobs");

            migrationBuilder.DropColumn(
                name: "CognitiveLevel",
                table: "AssignmentQuestions");

            migrationBuilder.DropColumn(
                name: "CurriculumNodeId",
                table: "AssignmentQuestions");

            migrationBuilder.DropColumn(
                name: "TagConfidence",
                table: "AssignmentQuestions");

            migrationBuilder.DropColumn(
                name: "TagConfirmed",
                table: "AssignmentQuestions");

            migrationBuilder.DropColumn(
                name: "TagSource",
                table: "AssignmentQuestions");
        }
    }
}
