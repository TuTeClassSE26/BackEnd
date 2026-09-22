using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttemptAntiCheatLevel1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastViolationAt",
                table: "AssignmentAttempts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubmitReason",
                table: "AssignmentAttempts",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ViolationCount",
                table: "AssignmentAttempts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ExamViolations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClientOccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Metadata = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    IdempotencyKey = table.Column<Guid>(type: "uuid", nullable: false),
                    IsCounted = table.Column<bool>(type: "boolean", nullable: false),
                    ResultViolationCount = table.Column<int>(type: "integer", nullable: false),
                    ResultAction = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ResultSessionStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ResultSubmitReason = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamViolations", x => x.Id);
                    table.CheckConstraint("CK_ExamViolations_MetadataLength", "\"Metadata\" IS NULL OR octet_length(\"Metadata\") <= 2048");
                    table.ForeignKey(
                        name: "FK_ExamViolations_AssignmentAttempts_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "AssignmentAttempts",
                        principalColumn: "AttemptId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExamViolations_AttemptId_IdempotencyKey",
                table: "ExamViolations",
                columns: new[] { "AttemptId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExamViolations_AttemptId_IncidentId_OccurredAt",
                table: "ExamViolations",
                columns: new[] { "AttemptId", "IncidentId", "OccurredAt" },
                filter: "\"IsCounted\" = true");

            migrationBuilder.CreateIndex(
                name: "IX_ExamViolations_AttemptId_OccurredAt",
                table: "ExamViolations",
                columns: new[] { "AttemptId", "OccurredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExamViolations");

            migrationBuilder.DropColumn(
                name: "LastViolationAt",
                table: "AssignmentAttempts");

            migrationBuilder.DropColumn(
                name: "SubmitReason",
                table: "AssignmentAttempts");

            migrationBuilder.DropColumn(
                name: "ViolationCount",
                table: "AssignmentAttempts");
        }
    }
}
