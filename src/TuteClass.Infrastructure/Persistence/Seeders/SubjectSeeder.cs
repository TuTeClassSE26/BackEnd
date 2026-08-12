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
            (SeedConstants.SubjectSoHocId, "Số học", "so hoc", "Môn Số học"),
            (SeedConstants.SubjectDaiSoId, "Đại số", "dai so", "Môn Đại số"),
            (SeedConstants.SubjectDaiSoVaGiaiTichId, "Đại số và Giải tích", "dai so va giai tich", "Môn Đại số và Giải tích"),
            (SeedConstants.SubjectGiaiTichId, "Giải tích", "giai tich", "Môn Giải tích"),
            (SeedConstants.SubjectHinhHocId, "Hình học", "hinh hoc", "Môn Hình học"),
            (SeedConstants.SubjectVanId, "Ngữ văn", "ngu van", "Môn Ngữ văn"),
            (SeedConstants.SubjectAnhId, "Tiếng Anh", "tieng anh", "Môn Tiếng Anh"),
            (SeedConstants.SubjectLyId, "Vật lý", "vat ly", "Môn Vật lý"),
            (SeedConstants.SubjectHoaId, "Hóa học", "hoa hoc", "Môn Hóa học"),
            (SeedConstants.SubjectSinhHocId, "Sinh học", "sinh hoc", "Môn Sinh học"),
            (SeedConstants.SubjectLichSuId, "Lịch sử", "lich su", "Môn Lịch sử"),
            (SeedConstants.SubjectDiaLyId, "Địa lý", "dia ly", "Môn Địa lý"),
            (SeedConstants.SubjectTinHocId, "Tin học", "tin hoc", "Môn Tin học"),
            (SeedConstants.SubjectGdcdId, "GDCD", "gdcd", "Môn Giáo dục công dân"),
            (SeedConstants.SubjectCongNgheId, "Công nghệ", "cong nghe", "Môn Công nghệ"),
            (SeedConstants.SubjectKhacId, "Khác", "khac", "Môn học khác")
        };

        var existingSubjects = await db.Subjects
            .IgnoreQueryFilters()
            .Where(s => SeedConstants.SeedSubjectIds.Contains(s.SubjectId))
            .ToDictionaryAsync(s => s.SubjectId, cancellationToken);
        var activeNormalizedNames = (await db.Subjects
                .IgnoreQueryFilters()
                .Where(subject => !subject.IsDeleted)
                .Select(subject => subject.NormalizedName)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var now = DateTime.UtcNow;
        var added = 0;
        var updated = 0;
        var existingByName = 0;

        foreach (var subject in subjects)
        {
            if (existingSubjects.TryGetValue(subject.Id, out var existingSubject))
            {
                if (!existingSubject.NormalizedName.Equals(
                        subject.Normalized,
                        StringComparison.OrdinalIgnoreCase) &&
                    activeNormalizedNames.Contains(subject.Normalized))
                {
                    existingByName++;
                    continue;
                }

                var needsUpdate =
                    existingSubject.SubjectName != subject.Name ||
                    existingSubject.NormalizedName != subject.Normalized ||
                    existingSubject.Description != subject.Description ||
                    existingSubject.Status != SubjectStatus.Active.ToString() ||
                    existingSubject.IsDeleted;

                if (needsUpdate)
                {
                    existingSubject.SubjectName = subject.Name;
                    existingSubject.NormalizedName = subject.Normalized;
                    existingSubject.Description = subject.Description;
                    existingSubject.Status = SubjectStatus.Active.ToString();
                    existingSubject.IsDeleted = false;
                    existingSubject.DeletedAt = null;
                    existingSubject.DeletedByUserId = null;
                    existingSubject.UpdatedAt = now;
                    activeNormalizedNames.Add(subject.Normalized);
                    updated++;
                }

                continue;
            }

            if (activeNormalizedNames.Contains(subject.Normalized))
            {
                existingByName++;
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
            activeNormalizedNames.Add(subject.Normalized);
            added++;
        }

        if (added == 0 && updated == 0)
        {
            logger.LogInformation("SubjectSeeder: catalog subjects already present.");
            return;
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "SubjectSeeder completed; InsertedCount={InsertedCount}, UpdatedCount={UpdatedCount}, " +
            "ExistingByNameCount={ExistingByNameCount}",
            added,
            updated,
            existingByName);
    }
}
