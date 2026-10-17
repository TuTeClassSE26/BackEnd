using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStemVisualReviewIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PublishedQuestionVersion",
                table: "AssignmentQuestions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublishedSnapshotHash",
                table: "AssignmentQuestions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PublishedVisualOperationId",
                table: "AssignmentQuestions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ReviewQuestionIdentity",
                columns: table => new
                {
                    QuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignmentJobId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceSequence = table.Column<int>(type: "integer", nullable: false),
                    GenerationHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CurrentVersion = table.Column<int>(type: "integer", nullable: false),
                    NextVisualVersion = table.Column<int>(type: "integer", nullable: false),
                    VisualId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedOperationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConcurrencyToken = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewQuestionIdentity", x => x.QuestionId);
                    table.ForeignKey(
                        name: "FK_ReviewQuestionIdentity_ExamImportJobs_AssignmentJobId",
                        column: x => x.AssignmentJobId,
                        principalTable: "ExamImportJobs",
                        principalColumn: "JobId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReviewQuestionRevision",
                columns: table => new
                {
                    QuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestionVersion = table.Column<int>(type: "integer", nullable: false),
                    RawQuestionJson = table.Column<string>(type: "text", nullable: false),
                    SnapshotJson = table.Column<string>(type: "text", nullable: false),
                    SnapshotHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    HashProfile = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SnapshotRefJson = table.Column<string>(type: "text", nullable: false),
                    VerificationStatus = table.Column<string>(type: "text", nullable: false),
                    EditedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewQuestionRevision", x => new { x.QuestionId, x.QuestionVersion });
                    table.ForeignKey(
                        name: "FK_ReviewQuestionRevision_ReviewQuestionIdentity_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "ReviewQuestionIdentity",
                        principalColumn: "QuestionId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VisualOperation",
                columns: table => new
                {
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    VisualJobId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignmentJobId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceSequence = table.Column<int>(type: "integer", nullable: false),
                    QuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestionVersion = table.Column<int>(type: "integer", nullable: false),
                    SnapshotHash = table.Column<string>(type: "text", nullable: false),
                    HashProfile = table.Column<string>(type: "text", nullable: false),
                    VisualId = table.Column<Guid>(type: "uuid", nullable: false),
                    VisualVersion = table.Column<int>(type: "integer", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RequestHash = table.Column<string>(type: "text", nullable: false),
                    Policy = table.Column<string>(type: "text", nullable: false),
                    ConfigurationJson = table.Column<string>(type: "text", nullable: false),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Necessity = table.Column<string>(type: "text", nullable: true),
                    DeadlineAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TerminalHash = table.Column<string>(type: "text", nullable: true),
                    TerminalJson = table.Column<string>(type: "text", nullable: true),
                    ConcurrencyToken = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisualOperation", x => x.OperationId);
                    table.ForeignKey(
                        name: "FK_VisualOperation_ReviewQuestionRevision_QuestionId_QuestionV~",
                        columns: x => new { x.QuestionId, x.QuestionVersion },
                        principalTable: "ReviewQuestionRevision",
                        principalColumns: new[] { "QuestionId", "QuestionVersion" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VisualCandidate",
                columns: table => new
                {
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ManifestJson = table.Column<string>(type: "text", nullable: false),
                    ManifestRefJson = table.Column<string>(type: "text", nullable: false),
                    OutputRefJson = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisualCandidate", x => x.OperationId);
                    table.ForeignKey(
                        name: "FK_VisualCandidate_VisualOperation_OperationId",
                        column: x => x.OperationId,
                        principalTable: "VisualOperation",
                        principalColumn: "OperationId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReviewQuestionIdentity_AssignmentJobId_SourceSequence",
                table: "ReviewQuestionIdentity",
                columns: new[] { "AssignmentJobId", "SourceSequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VisualOperation_IdempotencyKey",
                table: "VisualOperation",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VisualOperation_QuestionId_QuestionVersion",
                table: "VisualOperation",
                columns: new[] { "QuestionId", "QuestionVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_VisualOperation_VisualId_VisualVersion",
                table: "VisualOperation",
                columns: new[] { "VisualId", "VisualVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VisualOperation_VisualJobId",
                table: "VisualOperation",
                column: "VisualJobId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VisualCandidate");

            migrationBuilder.DropTable(
                name: "VisualOperation");

            migrationBuilder.DropTable(
                name: "ReviewQuestionRevision");

            migrationBuilder.DropTable(
                name: "ReviewQuestionIdentity");

            migrationBuilder.DropColumn(
                name: "PublishedQuestionVersion",
                table: "AssignmentQuestions");

            migrationBuilder.DropColumn(
                name: "PublishedSnapshotHash",
                table: "AssignmentQuestions");

            migrationBuilder.DropColumn(
                name: "PublishedVisualOperationId",
                table: "AssignmentQuestions");
        }
    }
}
