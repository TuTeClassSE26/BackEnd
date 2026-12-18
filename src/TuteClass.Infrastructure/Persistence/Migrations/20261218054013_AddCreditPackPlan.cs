using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCreditPackPlan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionOrders_Values",
                table: "SubscriptionOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServicePlans_Values",
                table: "ServicePlans");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionOrders_Values",
                table: "SubscriptionOrders",
                sql: "\"AmountVnd\" > 0 AND ((\"PlanCode\" = 'CreditPack' AND \"DurationMonths\" = 0) OR (\"PlanCode\" <> 'CreditPack' AND \"DurationMonths\" IN (1, 12)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServicePlans_Values",
                table: "ServicePlans",
                sql: "\"PriceVnd\" >= 0 AND ((\"Code\" = 'Free' AND \"DurationMonths\" = 0 AND NOT \"AllowsAi\" AND \"PriceVnd\" = 0) OR (\"Code\" = 'Monthly' AND \"DurationMonths\" = 1 AND \"AllowsAi\") OR (\"Code\" = 'Yearly' AND \"DurationMonths\" = 12 AND \"AllowsAi\") OR (\"Code\" = 'CreditPack' AND \"DurationMonths\" = 0 AND NOT \"AllowsAi\")) AND (NOT \"IsAvailable\" OR \"Code\" = 'Free' OR \"PriceVnd\" > 0)");

            // Not on sale and unpriced until an admin sets them, like the other plans.
            migrationBuilder.Sql("""
                INSERT INTO "ServicePlans" ("ServicePlanId", "Code", "Name", "PriceVnd", "DurationMonths", "AllowsAi", "IsAvailable", "AiCreditQuota", "IsDeleted", "CreatedAt")
                VALUES ('99999999-0000-0000-0000-000000000004', 'CreditPack', 'Điểm AI mua thêm', 0, 0, false, false, 5000, false, NOW())
                ON CONFLICT ("Code") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM \"ServicePlans\" WHERE \"Code\" = 'CreditPack';");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionOrders_Values",
                table: "SubscriptionOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ServicePlans_Values",
                table: "ServicePlans");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionOrders_Values",
                table: "SubscriptionOrders",
                sql: "\"AmountVnd\" > 0 AND \"DurationMonths\" IN (1, 12)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ServicePlans_Values",
                table: "ServicePlans",
                sql: "\"PriceVnd\" >= 0 AND ((\"Code\" = 'Free' AND \"DurationMonths\" = 0 AND NOT \"AllowsAi\" AND \"PriceVnd\" = 0) OR (\"Code\" = 'Monthly' AND \"DurationMonths\" = 1 AND \"AllowsAi\") OR (\"Code\" = 'Yearly' AND \"DurationMonths\" = 12 AND \"AllowsAi\")) AND (NOT \"IsAvailable\" OR \"Code\" = 'Free' OR \"PriceVnd\" > 0)");
        }
    }
}
