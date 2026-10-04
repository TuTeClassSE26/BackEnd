using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTeacherReferenceToAssignmentQuestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TeacherReferenceJson",
                table: "AssignmentQuestions",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttemptAnswerAnnotations_AttachmentId",
                table: "AttemptAnswerAnnotations",
                column: "AttachmentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AttemptAnswerAnnotations_AttachmentId",
                table: "AttemptAnswerAnnotations");

            migrationBuilder.DropColumn(
                name: "TeacherReferenceJson",
                table: "AssignmentQuestions");
        }
    }
}
