using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Điều phối migrate (optional) + versioned seed. Không chứa data demo.
/// </summary>
public sealed class DbSeeder(
    ApplicationDbContext db,
    IEnumerable<IDataSeeder> seeders,
    IOptions<DatabaseOptions> options,
    ILogger<DbSeeder> logger)
{
    public static async Task InitializeAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DbSeeder>();
        await seeder.RunAsync(cancellationToken);
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;

        if (settings.ApplyMigrationsOnStartup)
        {
            logger.LogInformation("Applying EF migrations...");
            await db.Database.MigrateAsync(cancellationToken);
        }

        if (!settings.SeedOnStartup)
        {
            logger.LogInformation("SeedOnStartup is disabled. Skipping seed.");
            return;
        }

        var history = await db.SeedHistories
            .AsNoTracking()
            .SingleOrDefaultAsync(h => h.Id == 1, cancellationToken);

        if (history is not null && history.Version == SeedConstants.CurrentVersion)
        {
            logger.LogInformation(
                "Seed version {Version} already applied. Skipping.",
                history.Version);
            return;
        }

        if (history is not null && history.Version != SeedConstants.CurrentVersion)
        {
            if (!settings.AllowReseed)
            {
                logger.LogWarning(
                    "Seed version mismatch (db={DbVersion}, code={CodeVersion}) but AllowReseed=false. Skipping reseed.",
                    history.Version,
                    SeedConstants.CurrentVersion);
                return;
            }

            logger.LogWarning(
                "Seed version mismatch (db={DbVersion}, code={CodeVersion}). Wiping seed-owned data and reseeding.",
                history.Version,
                SeedConstants.CurrentVersion);
            await WipeSeedOwnedDataAsync(cancellationToken);
        }
        else
        {
            logger.LogInformation(
                "No seed history found. Seeding version {Version}...",
                SeedConstants.CurrentVersion);
        }

        foreach (var seeder in seeders.OrderBy(s => s.Order))
        {
            logger.LogInformation("Running {Seeder} (Order={Order})...", seeder.GetType().Name, seeder.Order);
            await seeder.SeedAsync(db, cancellationToken);
        }

        await UpsertSeedHistoryAsync(cancellationToken);
        logger.LogInformation("Database seed completed. Version={Version}", SeedConstants.CurrentVersion);
    }

    private async Task WipeSeedOwnedDataAsync(CancellationToken cancellationToken)
    {
        // Hard-delete seed-owned rows (reverse FK order) so unique indexes stay clean.
        await db.ClassSettings
            .Where(s => SeedConstants.SeedClassIds.Contains(s.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.ClassStudents
            .IgnoreQueryFilters()
            .Where(cs => SeedConstants.SeedClassIds.Contains(cs.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.Classes
            .IgnoreQueryFilters()
            .Where(c => SeedConstants.SeedClassIds.Contains(c.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.TeacherSubjects
            .IgnoreQueryFilters()
            .Where(ts => ts.TeacherId == SeedConstants.TeacherProfileId)
            .ExecuteDeleteAsync(cancellationToken);

        await db.StudentProfiles
            .IgnoreQueryFilters()
            .Where(s => SeedConstants.SeedUserIds.Contains(s.UserId)
                        || s.StudentId == SeedConstants.Student1ProfileId
                        || s.StudentId == SeedConstants.Student2ProfileId
                        || s.StudentId == SeedConstants.Student3ProfileId)
            .ExecuteDeleteAsync(cancellationToken);

        await db.TeacherProfiles
            .IgnoreQueryFilters()
            .Where(t => t.TeacherId == SeedConstants.TeacherProfileId
                        || t.UserId == SeedConstants.TeacherUserId)
            .ExecuteDeleteAsync(cancellationToken);

        await db.Users
            .IgnoreQueryFilters()
            .Where(u => SeedConstants.SeedUserIds.Contains(u.UserId)
                        || SeedConstants.SeedEmails.Contains(u.Email))
            .ExecuteDeleteAsync(cancellationToken);

        await db.Subjects
            .IgnoreQueryFilters()
            .Where(s => SeedConstants.SeedSubjectIds.Contains(s.SubjectId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.SeedHistories
            .Where(h => h.Id == 1)
            .ExecuteDeleteAsync(cancellationToken);

        logger.LogInformation("Wipe of seed-owned data completed.");
    }

    private async Task UpsertSeedHistoryAsync(CancellationToken cancellationToken)
    {
        var history = await db.SeedHistories
            .SingleOrDefaultAsync(h => h.Id == 1, cancellationToken);

        if (history is null)
        {
            db.SeedHistories.Add(new SeedHistory
            {
                Id = 1,
                Version = SeedConstants.CurrentVersion,
                AppliedAtUtc = DateTime.UtcNow
            });
        }
        else
        {
            history.Version = SeedConstants.CurrentVersion;
            history.AppliedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
