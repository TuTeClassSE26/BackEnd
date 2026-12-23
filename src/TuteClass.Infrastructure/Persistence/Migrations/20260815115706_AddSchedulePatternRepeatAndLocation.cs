using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSchedulePatternRepeatAndLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "DaysOfWeek",
                table: "SchedulePatterns",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AddColumn<string>(
                name: "Location",
                table: "SchedulePatterns",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MeetingLink",
                table: "SchedulePatterns",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Occurrences",
                table: "SchedulePatterns",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RepeatEndType",
                table: "SchedulePatterns",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "None");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Location",
                table: "SchedulePatterns");

            migrationBuilder.DropColumn(
                name: "MeetingLink",
                table: "SchedulePatterns");

            migrationBuilder.DropColumn(
                name: "Occurrences",
                table: "SchedulePatterns");

            migrationBuilder.DropColumn(
                name: "RepeatEndType",
                table: "SchedulePatterns");

            migrationBuilder.AlterColumn<string>(
                name: "DaysOfWeek",
                table: "SchedulePatterns",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);
        }
    }
}
