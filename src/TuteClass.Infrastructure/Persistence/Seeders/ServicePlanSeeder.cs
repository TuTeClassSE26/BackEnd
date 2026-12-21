using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

public sealed class ServicePlanSeeder : IDataSeeder
{
    public int Order => 25;
    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        // Insert only: never overwrite prices or availability configured by an administrator.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "ServicePlans" ("ServicePlanId", "Code", "Name", "PriceVnd", "DurationMonths", "AllowsAi", "IsAvailable", "AiCreditQuota", "IsDeleted", "CreatedAt")
            VALUES ('99999999-0000-0000-0000-000000000001', 'Free', 'Free', 0, 0, false, true, 0, false, NOW()),
                   ('99999999-0000-0000-0000-000000000002', 'Monthly', 'Tháng', 299000, 1, true, true, 20000, false, NOW()),
                   ('99999999-0000-0000-0000-000000000003', 'Yearly', 'Năm', 2999000, 12, true, true, 240000, false, NOW()),
                   ('99999999-0000-0000-0000-000000000004', 'CreditPack', 'Điểm AI mua thêm', 0, 0, false, false, 5000, false, NOW())
            ON CONFLICT ("Code") DO NOTHING;
            """, cancellationToken);

        // Existing databases (e.g. the VPS) were seeded with the old 0đ / unavailable defaults.
        // Upgrade only rows still untouched (price 0 and not for sale); admin-edited rows are left alone.
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE "ServicePlans"
            SET "PriceVnd" = CASE "Code" WHEN 'Monthly' THEN 299000 ELSE 2999000 END,
                "IsAvailable" = true
            WHERE "Code" IN ('Monthly', 'Yearly') AND "PriceVnd" = 0 AND "IsAvailable" = false;
            """, cancellationToken);
    }
}
