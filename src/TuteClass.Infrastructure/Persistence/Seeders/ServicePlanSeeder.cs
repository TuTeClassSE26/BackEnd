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
                   ('99999999-0000-0000-0000-000000000002', 'Monthly', 'Tháng', 0, 1, true, false, 20000, false, NOW()),
                   ('99999999-0000-0000-0000-000000000003', 'Yearly', 'Năm', 0, 12, true, false, 240000, false, NOW()),
                   ('99999999-0000-0000-0000-000000000004', 'CreditPack', 'Điểm AI mua thêm', 0, 0, false, false, 5000, false, NOW())
            ON CONFLICT ("Code") DO NOTHING;
            """, cancellationToken);
    }
}
