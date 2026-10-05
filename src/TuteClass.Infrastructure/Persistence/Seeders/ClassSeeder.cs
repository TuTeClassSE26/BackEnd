using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

public sealed class ClassSeeder(ILogger<ClassSeeder> logger) : IDataSeeder
{
    public int Order => 40;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var existingClassIds = await db.Classes
            .IgnoreQueryFilters()
            .Where(c => SeedConstants.SeedClassIds.Contains(c.ClassId))
            .Select(c => c.ClassId)
            .ToListAsync(cancellationToken);

        if (!existingClassIds.Contains(SeedConstants.ClassToan9Id))
        {
            db.Classes.Add(new ClassEntity
            {
                ClassId = SeedConstants.ClassToan9Id,
                TeacherId = SeedConstants.TeacherProfileId,
                SubjectId = SeedConstants.SubjectToanId,
                ClassName = "Toán 9A",
                NormalizedClassName = ClassNameNormalizer.Normalize("Toán 9A"),
                GradeLevel = ClassGradeLevel.Grade9.ToStorageValue(),
                Description = "Lớp Toán 9 demo",
                FeeType = ClassFeeType.Monthly.ToString(),
                FeeAmount = 1_200_000m,
                Status = ClassStatus.Active.ToString(),
                ClassSettings = CreateDefaultSettings(),
                CreatedByUserId = SeedConstants.TeacherUserId,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        if (!existingClassIds.Contains(SeedConstants.ClassAnhUniversityId))
        {
            db.Classes.Add(new ClassEntity
            {
                ClassId = SeedConstants.ClassAnhUniversityId,
                TeacherId = SeedConstants.TeacherProfileId,
                SubjectId = SeedConstants.SubjectAnhId,
                ClassName = "Anh giao tiếp ĐH",
                NormalizedClassName = ClassNameNormalizer.Normalize("Anh giao tiếp ĐH"),
                GradeLevel = ClassGradeLevel.University.ToStorageValue(),
                Description = "Lớp Anh Đại học demo",
                FeeType = ClassFeeType.PerSession.ToString(),
                FeeAmount = 150_000m,
                Status = ClassStatus.Active.ToString(),
                ClassSettings = CreateDefaultSettings(),
                CreatedByUserId = SeedConstants.TeacherUserId,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        if (!existingClassIds.Contains(SeedConstants.ClassToan9BId))
        {
            db.Classes.Add(new ClassEntity
            {
                ClassId = SeedConstants.ClassToan9BId,
                TeacherId = SeedConstants.TeacherProfileId,
                SubjectId = SeedConstants.SubjectToanId,
                ClassName = "Toán 9B",
                NormalizedClassName = ClassNameNormalizer.Normalize("Toán 9B"),
                GradeLevel = ClassGradeLevel.Grade9.ToStorageValue(),
                Description = "Lớp Toán 9B demo (đích đổi lớp — chưa có học viên)",
                FeeType = ClassFeeType.Monthly.ToString(),
                FeeAmount = 1_200_000m,
                Status = ClassStatus.Active.ToString(),
                ClassSettings = CreateDefaultSettings(),
                CreatedByUserId = SeedConstants.TeacherUserId,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        async Task AddMembershipIfMissing(Guid id, Guid classId, Guid studentId, DateTime joinedAt)
        {
            var exists = await db.ClassStudents
                .IgnoreQueryFilters()
                .AnyAsync(cs => cs.ClassStudentId == id, cancellationToken);
            if (exists)
            {
                return;
            }

            db.ClassStudents.Add(new ClassStudent
            {
                ClassStudentId = id,
                ClassId = classId,
                StudentId = studentId,
                JoinedAt = joinedAt,
                Status = ClassStudentStatus.Active.ToString(),
                CreatedAt = now,
                IsDeleted = false
            });
        }

        await AddMembershipIfMissing(
            SeedConstants.ClassStudentToanS1Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.Student1ProfileId,
            now.AddDays(-30));
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentToanS2Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.Student2ProfileId,
            now.AddDays(-20));
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentToanS3Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.Student3ProfileId,
            now.AddDays(-18));
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentAnhS1Id,
            SeedConstants.ClassAnhUniversityId,
            SeedConstants.Student1ProfileId,
            now.AddDays(-15));
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentAnhS3Id,
            SeedConstants.ClassAnhUniversityId,
            SeedConstants.Student3ProfileId,
            now.AddDays(-10));

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("ClassSeeder: demo classes and memberships ready.");
    }

    private static ClassSettings CreateDefaultSettings() => new()
    {
        RequireStudentApproval = false,
        AllowStudentLeave = true,
        AllowStudentViewGrades = false,
        AllowFeedActivity = true,
        SessionDurationMinutes = TeachingScheduleDefaults.DefaultSessionDurationMinutes
    };
}
