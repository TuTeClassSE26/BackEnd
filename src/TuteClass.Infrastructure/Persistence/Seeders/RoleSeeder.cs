using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

public sealed class RoleSeeder(ILogger<RoleSeeder> logger) : IDataSeeder
{
    public int Order => 10;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var required = new (int RoleId, string RoleName, string Description)[]
        {
            (RoleNames.AdminRoleId, RoleNames.Admin, "System administrator"),
            (RoleNames.TeacherRoleId, RoleNames.Teacher, "Tutoring teacher"),
            (RoleNames.StudentRoleId, RoleNames.Student, "Student")
        };

        var existingIds = await db.Roles
            .IgnoreQueryFilters()
            .Select(r => r.RoleId)
            .ToListAsync(cancellationToken);

        var missing = required.Where(r => !existingIds.Contains(r.RoleId)).ToList();
        if (missing.Count == 0)
        {
            logger.LogInformation("RoleSeeder: roles already present.");
            return;
        }

        var now = DateTime.UtcNow;
        foreach (var role in missing)
        {
            db.Roles.Add(new Role
            {
                RoleId = role.RoleId,
                RoleName = role.RoleName,
                Description = role.Description,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("RoleSeeder: inserted {Count} missing roles.", missing.Count);
    }
}
