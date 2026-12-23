using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLearningKnowledgeCards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MatchingText",
                table: "AssignmentQuestions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LearningKnowledgeCards",
                columns: table => new
                {
                    CardId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherId = table.Column<Guid>(type: "uuid", nullable: false),
                    KnowledgeNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Term = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Definition = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    MatchText = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    BlankKeyword = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Example = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    CommonMistake = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    Hint = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsApproved = table.Column<bool>(type: "boolean", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningKnowledgeCards", x => x.CardId);
                    table.ForeignKey(
                        name: "FK_LearningKnowledgeCards_CurriculumNodes_KnowledgeNodeId",
                        column: x => x.KnowledgeNodeId,
                        principalTable: "CurriculumNodes",
                        principalColumn: "CurriculumNodeId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LearningKnowledgeCards_TeacherProfiles_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "TeacherProfiles",
                        principalColumn: "TeacherId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LearningKnowledgeCards_KnowledgeNodeId",
                table: "LearningKnowledgeCards",
                column: "KnowledgeNodeId");

            migrationBuilder.CreateIndex(
                name: "IX_LearningKnowledgeCards_TeacherId_KnowledgeNodeId",
                table: "LearningKnowledgeCards",
                columns: new[] { "TeacherId", "KnowledgeNodeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LearningKnowledgeCards");

            migrationBuilder.DropColumn(
                name: "MatchingText",
                table: "AssignmentQuestions");
        }
    }
}
