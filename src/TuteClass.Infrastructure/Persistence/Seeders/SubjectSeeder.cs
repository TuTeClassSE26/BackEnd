using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

public sealed class SubjectSeeder(ILogger<SubjectSeeder> logger) : IDataSeeder
{
    public int Order => 20;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var subjects = new (Guid Id, string Name, string Normalized, string? Description)[]
        {
            (SeedConstants.SubjectToanId, "Toán", "toan", "Môn Toán"),
            (SeedConstants.SubjectLyId, "Lý", "ly", "Môn Vật lý"),
            (SeedConstants.SubjectHoaId, "Hóa", "hoa", "Môn Hóa học"),
            (SeedConstants.SubjectAnhId, "Anh", "anh", "Môn Tiếng Anh"),
            (SeedConstants.SubjectVanId, "Văn", "van", "Môn Ngữ văn")
        };

        var existingIds = await db.Subjects
            .IgnoreQueryFilters()
            .Where(s => SeedConstants.SeedSubjectIds.Contains(s.SubjectId))
            .Select(s => s.SubjectId)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var added = 0;

        foreach (var subject in subjects)
        {
            if (existingIds.Contains(subject.Id))
            {
                continue;
            }

            db.Subjects.Add(new Subject
            {
                SubjectId = subject.Id,
                SubjectName = subject.Name,
                NormalizedName = subject.Normalized,
                Description = subject.Description,
                Status = SubjectStatus.Active.ToString(),
                CreatedByUserId = null,
                CreatedAt = now,
                IsDeleted = false
            });
            added++;
        }

        if (added == 0)
        {
            logger.LogInformation("SubjectSeeder: catalog subjects already present.");
            return;
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("SubjectSeeder: inserted {Count} subjects.", added);
    }
}
