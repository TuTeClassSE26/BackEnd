using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace TuteClass.Infrastructure.Persistence.Migrations;

public partial class AddAttemptGradesPublishedAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.AddColumn<DateTime>(name: "GradesPublishedAt", table: "AssignmentAttempts",
            type: "timestamp with time zone", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropColumn(name: "GradesPublishedAt", table: "AssignmentAttempts");
}
