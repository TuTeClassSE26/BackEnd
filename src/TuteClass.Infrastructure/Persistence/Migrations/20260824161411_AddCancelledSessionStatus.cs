using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCancelledSessionStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ClassSessions_Status",
                table: "ClassSessions");

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "ClassSessions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ClassSessions_Status",
                table: "ClassSessions",
                sql: "\"Status\" IN ('Scheduled', 'Completed', 'Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ClassSessions_Status",
                table: "ClassSessions");

            migrationBuilder.Sql(
                """
                UPDATE "ClassSessions"
                SET "Status" = 'Scheduled',
                    "IsDeleted" = TRUE,
                    "DeletedAt" = COALESCE("DeletedAt", "UpdatedAt", "CreatedAt", NOW())
                WHERE "Status" = 'Cancelled';
                """);

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "ClassSessions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ClassSessions_Status",
                table: "ClassSessions",
                sql: "\"Status\" IN ('Scheduled', 'Completed')");
        }
    }
}
