using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TuteClass.Infrastructure.Persistence;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20260921110000_AddAttemptAnswerAnnotations")]
public partial class AddAttemptAnswerAnnotations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AttemptAnswerAnnotations",
            columns: table => new
            {
                AnnotationId = table.Column<Guid>(type: "uuid", nullable: false),
                AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                QuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                AttachmentId = table.Column<Guid>(type: "uuid", nullable: false),
                PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                Revision = table.Column<int>(type: "integer", nullable: false),
                IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                DeletedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AttemptAnswerAnnotations", x => x.AnnotationId);
                table.ForeignKey(
                    name: "FK_AttemptAnswerAnnotations_AssignmentAttempts_AttemptId",
                    column: x => x.AttemptId,
                    principalTable: "AssignmentAttempts",
                    principalColumn: "AttemptId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AttemptAnswerAnnotations_StudentAnswerAttachments_AttachmentId",
                    column: x => x.AttachmentId,
                    principalTable: "StudentAnswerAttachments",
                    principalColumn: "AttachmentId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "UX_AttemptAnswerAnnotations_Attempt_Question_Attachment",
            table: "AttemptAnswerAnnotations",
            columns: new[] { "AttemptId", "QuestionId", "AttachmentId" },
            unique: true,
            filter: "\"IsDeleted\" = false");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AttemptAnswerAnnotations");
    }
}
