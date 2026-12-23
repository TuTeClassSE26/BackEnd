using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClassSessionDurationAndTeacherTeachingWindow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "TeachingWindowEnd",
                table: "TeacherProfiles",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(21, 0, 0));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "TeachingWindowStart",
                table: "TeacherProfiles",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(7, 0, 0));

            migrationBuilder.AddColumn<int>(
                name: "SessionDurationMinutes",
                table: "ClassSettings",
                type: "integer",
                nullable: false,
                defaultValue: 90);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TeachingWindowEnd",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "TeachingWindowStart",
                table: "TeacherProfiles");

            migrationBuilder.DropColumn(
                name: "SessionDurationMinutes",
                table: "ClassSettings");
        }
    }
}
