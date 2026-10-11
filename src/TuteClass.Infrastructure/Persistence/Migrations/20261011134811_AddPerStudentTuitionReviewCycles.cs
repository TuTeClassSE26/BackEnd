using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPerStudentTuitionReviewCycles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AdjustedAmount",
                table: "TuitionInvoices",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PublishedAt",
                table: "TuitionInvoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewDeadline",
                table: "TuitionInvoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TuitionEndDate",
                table: "ClassStudents",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TuitionStartDate",
                table: "ClassStudents",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TuitionEffectiveFrom",
                table: "ClassSettings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TuitionPerSessionPricing",
                table: "ClassSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "TuitionDateChanges",
                columns: table => new
                {
                    ChangeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    PreviousStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PreviousEndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    InvoiceChangesJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TuitionDateChanges", x => x.ChangeId);
                });

            migrationBuilder.CreateTable(
                name: "TuitionInvoiceSessions",
                columns: table => new
                {
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartDateTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UnitAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TuitionInvoiceSessions", x => new { x.InvoiceId, x.SessionId });
                    table.ForeignKey(
                        name: "FK_TuitionInvoiceSessions_TuitionInvoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "TuitionInvoices",
                        principalColumn: "InvoiceId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TuitionDateChanges_ClassId_StudentId_ChangedAt",
                table: "TuitionDateChanges",
                columns: new[] { "ClassId", "StudentId", "ChangedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TuitionDateChanges");

            migrationBuilder.DropTable(
                name: "TuitionInvoiceSessions");

            migrationBuilder.DropColumn(
                name: "AdjustedAmount",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "PublishedAt",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "ReviewDeadline",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "TuitionEndDate",
                table: "ClassStudents");

            migrationBuilder.DropColumn(
                name: "TuitionStartDate",
                table: "ClassStudents");

            migrationBuilder.DropColumn(
                name: "TuitionEffectiveFrom",
                table: "ClassSettings");

            migrationBuilder.DropColumn(
                name: "TuitionPerSessionPricing",
                table: "ClassSettings");
        }
    }
}
