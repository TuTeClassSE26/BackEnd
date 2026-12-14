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

        // Resolve each demo class to the row that already holds it. Older databases keep the demo classes
        // under earlier seed IDs; inserting the current ID again would break
        // UX_Classes_TeacherId_NormalizedClassName, so reuse the row with the same teacher + normalized name.
        var toan9AId = await EnsureSeedClassAsync(
            db,
            SeedConstants.ClassToan9Id,
            "Toán 9A",
            SeedConstants.SubjectToanId,
            ClassGradeLevel.Grade9,
            "Lớp Toán 9 demo",
            ClassFeeType.Monthly,
            1_200_000m,
            now,
            cancellationToken);
        var anhUniversityId = await EnsureSeedClassAsync(
            db,
            SeedConstants.ClassAnhUniversityId,
            "Anh giao tiếp ĐH",
            SeedConstants.SubjectAnhId,
            ClassGradeLevel.University,
            "Lớp Anh Đại học demo",
            ClassFeeType.PerSession,
            150_000m,
            now,
            cancellationToken);
        var toan9BId = await EnsureSeedClassAsync(
            db,
            SeedConstants.ClassToan9BId,
            "Toán 9B",
            SeedConstants.SubjectToanId,
            ClassGradeLevel.Grade9,
            "Lớp Toán 9B demo",
            ClassFeeType.Monthly,
            1_200_000m,
            now,
            cancellationToken);

        var toan9B = await db.Classes
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.ClassId == toan9BId, cancellationToken);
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
            toan9AId,
            SeedConstants.Student1ProfileId,
            SeedConstants.ClassToan9DemoJoinedAtUtc);
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentToanS2Id,
            toan9AId,
            SeedConstants.Student2ProfileId,
            SeedConstants.ClassToan9DemoJoinedAtUtc);
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentToanS3Id,
            toan9AId,
            SeedConstants.Student3ProfileId,
            SeedConstants.ClassToan9DemoJoinedAtUtc);
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentAnhS1Id,
            anhUniversityId,
            SeedConstants.Student1ProfileId,
            now.AddDays(-15));
        await AddMembershipIfMissing(
            SeedConstants.ClassStudentAnhS3Id,
            anhUniversityId,
            SeedConstants.Student3ProfileId,
            now.AddDays(-10));

        await AddMembershipIfMissing(
            Guid.Parse("66666666-6666-6666-6666-666666666622"),
            anhUniversityId,
            SeedConstants.Student2ProfileId,
            now.AddDays(-12));

        for (var index = 0; index < SeedConstants.SharedClassStudents.Length; index++)
        {
            var student = SeedConstants.SharedClassStudents[index];
            var slot = index + 4;
            await AddMembershipIfMissing(
                MembershipId(1, slot),
                toan9AId,
                student.ProfileId,
                SeedConstants.ClassToan9DemoJoinedAtUtc);
            await AddMembershipIfMissing(
                MembershipId(2, slot),
                anhUniversityId,
                student.ProfileId,
                now.AddDays(-9 + index));
        }

        for (var index = 0; index < SeedConstants.ClassToan9BStudents.Length; index++)
        {
            var student = SeedConstants.ClassToan9BStudents[index];
            await AddMembershipIfMissing(
                MembershipId(3, index),
                toan9BId,
                student.ProfileId,
                now.AddDays(-25 + index));
        }

        await RepairToan9AJoinedAtAsync(db, toan9AId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("ClassSeeder: demo classes and memberships ready.");
    }

    /// <summary>
    /// Progress/overview date range starts at JoinedAt — keep every Toán 9A demo student
    /// enrolled before the first seeded session so session lists stay aligned.
    /// </summary>
    private async Task RepairToan9AJoinedAtAsync(
        ApplicationDbContext db,
        Guid toan9AId,
        CancellationToken cancellationToken)
    {
        var target = SeedConstants.ClassToan9DemoJoinedAtUtc;
        var members = await db.ClassStudents
            .IgnoreQueryFilters()
            .Where(cs =>
                cs.ClassId == toan9AId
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

    /// <summary>
    /// Returns the ClassId that holds this demo class, inserting it only when neither the seed ID
    /// nor an active class of the demo teacher with the same normalized name exists.
    /// </summary>
    private async Task<Guid> EnsureSeedClassAsync(
        ApplicationDbContext db,
        Guid seedClassId,
        string className,
        Guid subjectId,
        ClassGradeLevel gradeLevel,
        string description,
        ClassFeeType feeType,
        decimal feeAmount,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var existsById = await db.Classes
            .IgnoreQueryFilters()
            .AnyAsync(c => c.ClassId == seedClassId, cancellationToken)
            || db.Classes.Local.Any(c => c.ClassId == seedClassId);
        if (existsById)
        {
            return seedClassId;
        }

        var normalizedName = ClassNameNormalizer.Normalize(className);
        var existingIdByName = await db.Classes
            .IgnoreQueryFilters()
            .Where(c =>
                c.TeacherId == SeedConstants.TeacherProfileId
                && c.NormalizedClassName == normalizedName
                && !c.IsDeleted)
            .Select(c => (Guid?)c.ClassId)
            .FirstOrDefaultAsync(cancellationToken);
        if (existingIdByName is { } existingId)
        {
            logger.LogInformation(
                "ClassSeeder: demo class {ClassName} already exists as {ExistingClassId} (seed ID {SeedClassId}); reusing it.",
                className,
                existingId,
                seedClassId);
            return existingId;
        }

        db.Classes.Add(new ClassEntity
        {
            ClassId = seedClassId,
            TeacherId = SeedConstants.TeacherProfileId,
            SubjectId = subjectId,
            ClassName = className,
            NormalizedClassName = normalizedName,
            GradeLevel = gradeLevel.ToStorageValue(),
            Description = description,
            FeeType = feeType.ToString(),
            FeeAmount = feeAmount,
            Status = ClassStatus.Active.ToString(),
            ClassSettings = CreateDefaultSettings(),
            CreatedByUserId = SeedConstants.TeacherUserId,
            CreatedAt = now,
            IsDeleted = false
        });
        return seedClassId;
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
