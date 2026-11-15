using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAiCredits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AiCreditLimit",
                table: "TeacherSubscriptions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "AiCreditsReserved",
                table: "TeacherSubscriptions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "AiCreditsUsed",
                table: "TeacherSubscriptions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "AiCredits",
                table: "SubscriptionOrders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "AiCreditQuota",
                table: "ServicePlans",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AiCreditReservations",
                columns: table => new
                {
                    ReservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Feature = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    EstimatedCredits = table.Column<int>(type: "integer", nullable: false),
                    ChargedCredits = table.Column<int>(type: "integer", nullable: true),
                    InputTokens = table.Column<int>(type: "integer", nullable: false),
                    OutputTokens = table.Column<int>(type: "integer", nullable: false),
                    CostUsd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiCreditReservations", x => x.ReservationId);
                    table.CheckConstraint("CK_AiCreditReservations_Credits", "\"EstimatedCredits\" > 0 AND (\"ChargedCredits\" IS NULL OR \"ChargedCredits\" >= 0)");
                    table.ForeignKey(
                        name: "FK_AiCreditReservations_TeacherProfiles_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "TeacherProfiles",
                        principalColumn: "TeacherId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AiCreditReservations_TeacherSubscriptions_TeacherSubscripti~",
                        column: x => x.TeacherSubscriptionId,
                        principalTable: "TeacherSubscriptions",
                        principalColumn: "TeacherSubscriptionId",
                        onDelete: ReferentialAction.Restrict);
                });

            // Default quotas (admins can change them per plan and per teacher), then grant existing
            // orders and periods the quota of their plan so current subscribers keep using AI.
            migrationBuilder.Sql("""
                UPDATE "ServicePlans" SET "AiCreditQuota" = CASE "Code"
                    WHEN 'Monthly' THEN 20000
                    WHEN 'Yearly' THEN 240000
                    ELSE 0 END;
                UPDATE "SubscriptionOrders" o SET "AiCredits" = p."AiCreditQuota"
                    FROM "ServicePlans" p WHERE p."ServicePlanId" = o."ServicePlanId";
                UPDATE "TeacherSubscriptions" s SET "AiCreditLimit" = p."AiCreditQuota"
                    FROM "ServicePlans" p WHERE p."Code" = s."PlanCode";
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TeacherSubscriptions_AiCredits",
                table: "TeacherSubscriptions",
                sql: "\"AiCreditLimit\" >= 0 AND \"AiCreditsUsed\" >= 0 AND \"AiCreditsReserved\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionOrders_AiCredits",
                table: "SubscriptionOrders",
                sql: "\"AiCredits\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServicePlans_AiCreditQuota",
                table: "ServicePlans",
                sql: "\"AiCreditQuota\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_AiCreditReservations_ReferenceId",
                table: "AiCreditReservations",
                column: "ReferenceId",
                unique: true,
                filter: "\"ReferenceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AiCreditReservations_Status_ExpiresAt",
                table: "AiCreditReservations",
                columns: new[] { "Status", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AiCreditReservations_TeacherId_CreatedAt",
                table: "AiCreditReservations",
                columns: new[] { "TeacherId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AiCreditReservations_TeacherSubscriptionId",
                table: "AiCreditReservations",
                column: "TeacherSubscriptionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiCreditReservations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TeacherSubscriptions_AiCredits",
                table: "TeacherSubscriptions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionOrders_AiCredits",
                table: "SubscriptionOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServicePlans_AiCreditQuota",
                table: "ServicePlans");

            migrationBuilder.DropColumn(
                name: "AiCreditLimit",
                table: "TeacherSubscriptions");

            migrationBuilder.DropColumn(
                name: "AiCreditsReserved",
                table: "TeacherSubscriptions");

            migrationBuilder.DropColumn(
                name: "AiCreditsUsed",
                table: "TeacherSubscriptions");

            migrationBuilder.DropColumn(
                name: "AiCredits",
                table: "SubscriptionOrders");

            migrationBuilder.DropColumn(
                name: "AiCreditQuota",
                table: "ServicePlans");
        }
    }
}
