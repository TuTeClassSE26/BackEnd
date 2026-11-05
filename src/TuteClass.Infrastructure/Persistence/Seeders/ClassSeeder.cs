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
                Description = "Lớp Toán 9B demo",
                FeeType = ClassFeeType.Monthly.ToString(),
                FeeAmount = 1_200_000m,
                Status = ClassStatus.Active.ToString(),
                ClassSettings = CreateDefaultSettings(),
                CreatedByUserId = SeedConstants.TeacherUserId,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        var toan9B = await db.Classes
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.ClassId == SeedConstants.ClassToan9BId, cancellationToken);
        if (toan9B is not null
            && toan9B.Description == "Lớp Toán 9B demo (đích đổi lớp — chưa có học viên)")
        {
            toan9B.Description = "Lớp Toán 9B demo";
        }

        await db.SaveChangesAsync(cancellationToken);

        async Task AddMembershipIfMissing(Guid id, Guid classId, Guid studentId, DateTime joinedAt)
        {
            var exists = await db.ClassStudents
                .IgnoreQueryFilters()
                .AnyAsync(
                    cs => cs.ClassStudentId == id
                        || (cs.ClassId == classId && cs.StudentId == studentId && !cs.IsDeleted),
                    cancellationToken);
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
            SeedConstants.ClassToan9DemoJoinedAtUtc);
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentToanS2Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.Student2ProfileId,
            SeedConstants.ClassToan9DemoJoinedAtUtc);
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentToanS3Id,
            SeedConstants.ClassToan9Id,
            SeedConstants.Student3ProfileId,
            SeedConstants.ClassToan9DemoJoinedAtUtc);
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

        await AddMembershipIfMissing(
            Guid.Parse("66666666-6666-6666-6666-666666666622"),
            SeedConstants.ClassAnhUniversityId,
            SeedConstants.Student2ProfileId,
            now.AddDays(-12));

        for (var index = 0; index < SeedConstants.SharedClassStudents.Length; index++)
        {
            var student = SeedConstants.SharedClassStudents[index];
            var slot = index + 4;
            await AddMembershipIfMissing(
                MembershipId(1, slot),
                SeedConstants.ClassToan9Id,
                student.ProfileId,
                SeedConstants.ClassToan9DemoJoinedAtUtc);
            await AddMembershipIfMissing(
                MembershipId(2, slot),
                SeedConstants.ClassAnhUniversityId,
                student.ProfileId,
                now.AddDays(-9 + index));
        }

        for (var index = 0; index < SeedConstants.ClassToan9BStudents.Length; index++)
        {
            var student = SeedConstants.ClassToan9BStudents[index];
            await AddMembershipIfMissing(
                MembershipId(3, index),
                SeedConstants.ClassToan9BId,
                student.ProfileId,
                now.AddDays(-25 + index));
        }

        await RepairToan9AJoinedAtAsync(db, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("ClassSeeder: demo classes and memberships ready.");
    }

    /// <summary>
    /// Progress/overview date range starts at JoinedAt — keep every Toán 9A demo student
    /// enrolled before the first seeded session so session lists stay aligned.
    /// </summary>
    private async Task RepairToan9AJoinedAtAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var target = SeedConstants.ClassToan9DemoJoinedAtUtc;
        var members = await db.ClassStudents
            .IgnoreQueryFilters()
            .Where(cs =>
                cs.ClassId == SeedConstants.ClassToan9Id
                && !cs.IsDeleted
                && cs.JoinedAt != target)
            .ToListAsync(cancellationToken);
        if (members.Count == 0)
        {
            return;
        }

        foreach (var member in members)
        {
            member.JoinedAt = target;
        }

        logger.LogInformation(
            "ClassSeeder: aligned JoinedAt for {Count} Toán 9A students to {JoinedAt:u}.",
            members.Count,
            target);
    }

    private static Guid MembershipId(int series, int slot) =>
        Guid.Parse($"66666666-6666-6666-6666-6666666666{series:X1}{slot:X1}");

    private static ClassSettings CreateDefaultSettings() => new()
    {
        RequireStudentApproval = false,
        AllowStudentLeave = true,
        AllowFeedActivity = true,
        SessionDurationMinutes = TeachingScheduleDefaults.DefaultSessionDurationMinutes
    };
}
