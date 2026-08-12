using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClassGradeLevelAndSeedHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE "Classes"
                ADD COLUMN IF NOT EXISTS "GradeLevel" character varying(20) NOT NULL DEFAULT '';

                UPDATE "Classes"
                SET "GradeLevel" = 'Other'
                WHERE "GradeLevel" = '';

                UPDATE "Classes"
                SET "GradeLevel" = substring("GradeLevel" from 6)
                WHERE "GradeLevel" ~ '^Grade([1-9]|1[0-2])$';

                ALTER TABLE "Classes"
                ALTER COLUMN "GradeLevel" TYPE character varying(20),
                ALTER COLUMN "GradeLevel" DROP DEFAULT;
                """);

            migrationBuilder.CreateTable(
                name: "__SeedHistory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    AppliedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK___SeedHistory", x => x.Id);
                });

            migrationBuilder.Sql(
                """
                CREATE INDEX IF NOT EXISTS "IX_Classes_GradeLevel"
                ON "Classes" ("GradeLevel")
                WHERE "IsDeleted" = false;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "__SeedHistory");

            migrationBuilder.Sql(
                """
                DROP INDEX IF EXISTS "IX_Classes_GradeLevel";
                ALTER TABLE "Classes" DROP COLUMN IF EXISTS "GradeLevel";
                """);
        }
    }
}
