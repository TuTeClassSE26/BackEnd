using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCurriculumCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TextbookSeries",
                columns: table => new
                {
                    TextbookSeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TextbookSeries", x => x.TextbookSeriesId);
                });

            migrationBuilder.CreateTable(
                name: "CurriculumNodes",
                columns: table => new
                {
                    CurriculumNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    TextbookSeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    GradeLevel = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    NodeType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Requirement = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ProgramLabel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CurriculumNodes", x => x.CurriculumNodeId);
                    table.ForeignKey(
                        name: "FK_CurriculumNodes_CurriculumNodes_ParentId",
                        column: x => x.ParentId,
                        principalTable: "CurriculumNodes",
                        principalColumn: "CurriculumNodeId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CurriculumNodes_Subjects_SubjectId",
                        column: x => x.SubjectId,
                        principalTable: "Subjects",
                        principalColumn: "SubjectId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CurriculumNodes_TextbookSeries_TextbookSeriesId",
                        column: x => x.TextbookSeriesId,
                        principalTable: "TextbookSeries",
                        principalColumn: "TextbookSeriesId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CurriculumNodes_ParentId",
                table: "CurriculumNodes",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_CurriculumNodes_TextbookSeriesId",
                table: "CurriculumNodes",
                column: "TextbookSeriesId");

            migrationBuilder.CreateIndex(
                name: "IX_CurriculumNodes_Tree",
                table: "CurriculumNodes",
                columns: new[] { "SubjectId", "GradeLevel", "TextbookSeriesId", "ParentId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "UX_CurriculumNodes_Code",
                table: "CurriculumNodes",
                column: "Code",
                unique: true,
                filter: "\"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "UX_TextbookSeries_Code",
                table: "TextbookSeries",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CurriculumNodes");

            migrationBuilder.DropTable(
                name: "TextbookSeries");
        }
    }
}
