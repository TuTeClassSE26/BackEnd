using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HardenExamImportDay1Reliability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ClaimExpiresAt",
                table: "OutboxMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClaimId",
                table: "OutboxMessages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConcurrencyToken",
                table: "OutboxMessages",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.Sql(
                """
                UPDATE "OutboxMessages"
                SET "ConcurrencyToken" = gen_random_uuid()
                WHERE "ConcurrencyToken" = '00000000-0000-0000-0000-000000000000';

                UPDATE "ExamImportJobs"
                SET "DocumentId" = "JobId"
                WHERE "DocumentId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "DocumentId",
                table: "ExamImportJobs",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConcurrencyToken",
                table: "ExamImportJobs",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.Sql(
                """
                UPDATE "ExamImportJobs"
                SET "ConcurrencyToken" = gen_random_uuid()
                WHERE "ConcurrencyToken" = '00000000-0000-0000-0000-000000000000';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Status_ClaimExpiresAt",
                table: "OutboxMessages",
                columns: new[] { "Status", "ClaimExpiresAt" });

            migrationBuilder.Sql(
                """
                UPDATE "ExamImportJobs"
                SET "Progress" = GREATEST(0, LEAST(100, "Progress"))
                WHERE "Progress" < 0 OR "Progress" > 100;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamImportJobs_Progress",
                table: "ExamImportJobs",
                sql: "\"Progress\" BETWEEN 0 AND 100");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_Status_ClaimExpiresAt",
                table: "OutboxMessages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamImportJobs_Progress",
                table: "ExamImportJobs");

            migrationBuilder.DropColumn(
                name: "ClaimExpiresAt",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "ClaimId",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "ConcurrencyToken",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "ConcurrencyToken",
                table: "ExamImportJobs");

            migrationBuilder.AlterColumn<Guid>(
                name: "DocumentId",
                table: "ExamImportJobs",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
