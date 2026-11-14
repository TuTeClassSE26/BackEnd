using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLearningPathAdaptation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AdjustedByPreTest",
                table: "LearningPathStages",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "PreTestPercent",
                table: "LearningPathStages",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreTestQuestionCount",
                table: "LearningPathStages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RemedialCount",
                table: "LearningPathStages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "HasPreTest",
                table: "LearningPaths",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "LearningFlashcardReviews",
                columns: table => new
                {
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    LearningPathId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActivityId = table.Column<Guid>(type: "uuid", nullable: false),
                    CardId = table.Column<Guid>(type: "uuid", nullable: false),
                    KnowledgeNodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Box = table.Column<int>(type: "integer", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ReviewCount = table.Column<int>(type: "integer", nullable: false),
                    LapseCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningFlashcardReviews", x => x.ReviewId);
                    table.ForeignKey(
                        name: "FK_LearningFlashcardReviews_LearningPathActivities_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "LearningPathActivities",
                        principalColumn: "ActivityId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LearningFlashcardReviews_LearningPaths_LearningPathId",
                        column: x => x.LearningPathId,
                        principalTable: "LearningPaths",
                        principalColumn: "LearningPathId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LearningFlashcardReviews_ActivityId",
                table: "LearningFlashcardReviews",
                column: "ActivityId");

            migrationBuilder.CreateIndex(
                name: "IX_LearningFlashcardReviews_PathId_DueDate",
                table: "LearningFlashcardReviews",
                columns: new[] { "LearningPathId", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "UX_LearningFlashcardReviews_PathId_CardId",
                table: "LearningFlashcardReviews",
                columns: new[] { "LearningPathId", "CardId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LearningFlashcardReviews");

            migrationBuilder.DropColumn(
                name: "AdjustedByPreTest",
                table: "LearningPathStages");

            migrationBuilder.DropColumn(
                name: "PreTestPercent",
                table: "LearningPathStages");

            migrationBuilder.DropColumn(
                name: "PreTestQuestionCount",
                table: "LearningPathStages");

            migrationBuilder.DropColumn(
                name: "RemedialCount",
                table: "LearningPathStages");

            migrationBuilder.DropColumn(
                name: "HasPreTest",
                table: "LearningPaths");
        }
    }
}
