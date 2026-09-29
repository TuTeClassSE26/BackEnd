using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialLibraryFolders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FolderId",
                table: "LearningMaterials",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MaterialFolders",
                columns: table => new
                {
                    FolderId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentFolderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialFolders", x => x.FolderId);
                    table.ForeignKey(
                        name: "FK_MaterialFolders_MaterialFolders_ParentFolderId",
                        column: x => x.ParentFolderId,
                        principalTable: "MaterialFolders",
                        principalColumn: "FolderId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialFolders_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "Users",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LearningMaterials_FolderId",
                table: "LearningMaterials",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialFolders_OwnerId_NormalizedName",
                table: "MaterialFolders",
                columns: new[] { "OwnerId", "NormalizedName" },
                unique: true,
                filter: "\"IsDeleted\" = false AND \"ParentFolderId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialFolders_OwnerId_ParentFolderId_NormalizedName",
                table: "MaterialFolders",
                columns: new[] { "OwnerId", "ParentFolderId", "NormalizedName" },
                unique: true,
                filter: "\"IsDeleted\" = false AND \"ParentFolderId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialFolders_ParentFolderId",
                table: "MaterialFolders",
                column: "ParentFolderId");

            migrationBuilder.AddForeignKey(
                name: "FK_LearningMaterials_MaterialFolders_FolderId",
                table: "LearningMaterials",
                column: "FolderId",
                principalTable: "MaterialFolders",
                principalColumn: "FolderId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LearningMaterials_MaterialFolders_FolderId",
                table: "LearningMaterials");

            migrationBuilder.DropTable(
                name: "MaterialFolders");

            migrationBuilder.DropIndex(
                name: "IX_LearningMaterials_FolderId",
                table: "LearningMaterials");

            migrationBuilder.DropColumn(
                name: "FolderId",
                table: "LearningMaterials");
        }
    }
}
