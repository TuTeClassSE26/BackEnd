using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PreventDuplicateTeacherClassNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NormalizedClassName",
                table: "Classes",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "Classes"
                SET "NormalizedClassName" = upper(
                    regexp_replace(
                        btrim("ClassName"),
                        '[[:space:]]+',
                        ' ',
                        'g'));

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM "Classes"
                        WHERE "IsDeleted" = false
                        GROUP BY "TeacherId", "NormalizedClassName"
                        HAVING COUNT(*) > 1)
                    THEN
                        RAISE EXCEPTION
                            'Cannot enforce unique class names because a teacher has duplicate active class names.';
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedClassName",
                table: "Classes",
                type: "character varying(255)",
                maxLength: 255,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(255)",
                oldMaxLength: 255,
                oldNullable: true);

            migrationBuilder.DropIndex(
                name: "UX_Classes_TeacherId_ClassName",
                table: "Classes");

            migrationBuilder.CreateIndex(
                name: "UX_Classes_TeacherId_NormalizedClassName",
                table: "Classes",
                columns: new[] { "TeacherId", "NormalizedClassName" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Classes_TeacherId_NormalizedClassName",
                table: "Classes");

            migrationBuilder.DropColumn(
                name: "NormalizedClassName",
                table: "Classes");

            migrationBuilder.CreateIndex(
                name: "UX_Classes_TeacherId_ClassName",
                table: "Classes",
                columns: new[] { "TeacherId", "ClassName" },
                unique: true,
                filter: "\"IsDeleted\" = false");
        }
    }
}
