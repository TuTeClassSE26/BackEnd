using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMonthlyTuitionPeriodDatesAndRemoveScoreVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowStudentViewGrades",
                table: "ClassSettings");

            migrationBuilder.DropColumn(
                name: "AllowViewScore",
                table: "Assignments");

            migrationBuilder.AddColumn<DateOnly>(
                name: "TuitionEndDate",
                table: "ClassSettings",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TuitionStartDate",
                table: "ClassSettings",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TuitionEndDate",
                table: "ClassSettings");

            migrationBuilder.DropColumn(
                name: "TuitionStartDate",
                table: "ClassSettings");

            migrationBuilder.AddColumn<bool>(
                name: "AllowStudentViewGrades",
                table: "ClassSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowViewScore",
                table: "Assignments",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
