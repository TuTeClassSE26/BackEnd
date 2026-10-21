using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionTuitionCycles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_TuitionInvoices_ClassId_StudentId_Month_Year",
                table: "TuitionInvoices");

            migrationBuilder.AddColumn<int>(
                name: "CycleSessions",
                table: "TuitionInvoices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "PeriodEnd",
                table: "TuitionInvoices",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "PeriodNumber",
                table: "TuitionInvoices",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "PeriodStart",
                table: "TuitionInvoices",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));


            migrationBuilder.AddColumn<int>(
                name: "TuitionCycleSessions",
                table: "ClassSettings",
                type: "integer",
                nullable: false,
                defaultValue: 8);

            // Preserve existing period boundaries and payments when introducing session cycles.
            migrationBuilder.Sql("""
                UPDATE "TuitionInvoices" i
                SET "PeriodStart" = make_timestamp(i."Year", i."Month", 1, 0, 0, 0) AT TIME ZONE 'Asia/Ho_Chi_Minh',
                    "PeriodEnd" = (make_timestamp(i."Year", i."Month", 1, 0, 0, 0)
                        + make_interval(months => i."PeriodMonths")) AT TIME ZONE 'Asia/Ho_Chi_Minh',
                    "PeriodNumber" = ((i."Month" - COALESCE(s."TuitionStartMonth", 1) + 12) % 12)
                        / GREATEST(i."PeriodMonths", 1) + 1
                FROM "Classes" c LEFT JOIN "ClassSettings" s ON s."ClassId" = c."ClassId"
                WHERE i."ClassId" = c."ClassId";
                """);

            migrationBuilder.CreateIndex(
                name: "UX_TuitionInvoices_ClassId_StudentId_PeriodStart",
                table: "TuitionInvoices",
                columns: new[] { "ClassId", "StudentId", "PeriodStart" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_TuitionInvoices_ClassId_StudentId_PeriodStart",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "CycleSessions",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "PeriodEnd",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "PeriodNumber",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "PeriodStart",
                table: "TuitionInvoices");


            migrationBuilder.DropColumn(
                name: "TuitionCycleSessions",
                table: "ClassSettings");

            migrationBuilder.CreateIndex(
                name: "UX_TuitionInvoices_ClassId_StudentId_Month_Year",
                table: "TuitionInvoices",
                columns: new[] { "ClassId", "StudentId", "Month", "Year" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }
    }
}
