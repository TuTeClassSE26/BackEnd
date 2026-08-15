using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TuteClass.Infrastructure.Persistence;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20260815143000_DropSchedulePatternLocationAndMeetingLink")]
public sealed class DropSchedulePatternLocationAndMeetingLink : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Location",
            table: "SchedulePatterns");

        migrationBuilder.DropColumn(
            name: "MeetingLink",
            table: "SchedulePatterns");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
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
    }
}
