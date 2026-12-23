using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillGradesPublishedAtForReleasedAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Students now see scores only after the teacher publishes grades (GradesPublishedAt).
            // Keep attempts that were already visible under the old "deadline passed" rule visible.
            migrationBuilder.Sql("""
                UPDATE "AssignmentAttempts" AS at
                SET "GradesPublishedAt" = NOW()
                FROM "Assignments" AS a
                WHERE at."AssignmentId" = a."AssignmentId"
                  AND at."GradesPublishedAt" IS NULL
                  AND at."IsDeleted" = FALSE
                  AND at."Status" = 'Graded'
                  AND at."Score" IS NOT NULL
                  AND a."Deadline" IS NOT NULL
                  AND a."Deadline" <= NOW();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
