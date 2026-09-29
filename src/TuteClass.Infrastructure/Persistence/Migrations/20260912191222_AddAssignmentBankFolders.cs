using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAssignmentBankFolders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BankRemovedAt",
                table: "Assignments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BankRemovedByUserId",
                table: "Assignments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConcurrencyToken",
                table: "Assignments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Existing records need usable versions: Guid.Empty is rejected by mutation contracts.
            migrationBuilder.Sql("UPDATE \"Assignments\" SET \"ConcurrencyToken\" = gen_random_uuid();");

            migrationBuilder.AddColumn<Guid>(
                name: "FolderId",
                table: "Assignments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsRemovedFromBank",
                table: "Assignments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AssignmentFolders",
                columns: table => new
                {
                    FolderId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentFolderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ConcurrencyToken = table.Column<Guid>(type: "uuid", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssignmentFolders", x => x.FolderId);
                    table.CheckConstraint("CK_AssignmentFolders_NotOwnParent", "\"ParentFolderId\" IS NULL OR \"ParentFolderId\" <> \"FolderId\"");
                    table.ForeignKey(
                        name: "FK_AssignmentFolders_AssignmentFolders_ParentFolderId",
                        column: x => x.ParentFolderId,
                        principalTable: "AssignmentFolders",
                        principalColumn: "FolderId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssignmentFolders_TeacherProfiles_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "TeacherProfiles",
                        principalColumn: "TeacherId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_BankListing",
                table: "Assignments",
                columns: new[] { "CreatedByTeacherId", "FolderId", "CreatedAt", "AssignmentId" },
                filter: "\"IsDeleted\" = false AND \"IsRemovedFromBank\" = false");

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_FolderId",
                table: "Assignments",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentFolders_ParentFolderId",
                table: "AssignmentFolders",
                column: "ParentFolderId");

            migrationBuilder.CreateIndex(
                name: "UX_AssignmentFolders_ChildName",
                table: "AssignmentFolders",
                columns: new[] { "TeacherId", "ParentFolderId", "NormalizedName" },
                unique: true,
                filter: "\"IsDeleted\" = false AND \"ParentFolderId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_AssignmentFolders_RootName",
                table: "AssignmentFolders",
                columns: new[] { "TeacherId", "NormalizedName" },
                unique: true,
                filter: "\"IsDeleted\" = false AND \"ParentFolderId\" IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Assignments_AssignmentFolders_FolderId",
                table: "Assignments",
                column: "FolderId",
                principalTable: "AssignmentFolders",
                principalColumn: "FolderId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assignments_AssignmentFolders_FolderId",
                table: "Assignments");

            migrationBuilder.DropTable(
                name: "AssignmentFolders");

            migrationBuilder.DropIndex(
                name: "IX_Assignments_BankListing",
                table: "Assignments");

            migrationBuilder.DropIndex(
                name: "IX_Assignments_FolderId",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "BankRemovedAt",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "BankRemovedByUserId",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "ConcurrencyToken",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "FolderId",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "IsRemovedFromBank",
                table: "Assignments");

        }
    }
}
