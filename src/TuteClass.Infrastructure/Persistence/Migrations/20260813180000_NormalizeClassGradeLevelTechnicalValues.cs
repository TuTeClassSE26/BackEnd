using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20260813180000_NormalizeClassGradeLevelTechnicalValues")]
public sealed class NormalizeClassGradeLevelTechnicalValues : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE "Classes"
            SET "GradeLevel" = 'Grade' || "GradeLevel"
            WHERE "GradeLevel" IN ('1', '2', '3', '4', '5', '6', '7', '8', '9', '10', '11', '12');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE "Classes"
            SET "GradeLevel" = substring("GradeLevel" from 6)
            WHERE "GradeLevel" IN (
                'Grade1', 'Grade2', 'Grade3', 'Grade4', 'Grade5', 'Grade6',
                'Grade7', 'Grade8', 'Grade9', 'Grade10', 'Grade11', 'Grade12');
            """);
    }
}
