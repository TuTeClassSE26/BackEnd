using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class ClassSeederTests
{
    // Earlier seed versions stored the demo classes under these IDs; databases seeded back then still have them.
    private static readonly Guid LegacyToan9AId = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly Guid LegacyAnhId = Guid.Parse("55555555-5555-5555-5555-555555555502");
    private static readonly Guid LegacyToan9BId = Guid.Parse("55555555-5555-5555-5555-555555555503");

    [Fact]
    public async Task SeedAsync_OnEmptyDatabase_CreatesDemoClassesOnceAcrossRuns()
    {
        await using var db = CreateDbContext();
        var sut = new ClassSeeder(NullLogger<ClassSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);
        var membershipCount = await db.ClassStudents.CountAsync();
        await sut.SeedAsync(db, CancellationToken.None);

        var classIds = await db.Classes.Select(c => c.ClassId).ToListAsync();
        classIds.Should().BeEquivalentTo(SeedConstants.SeedClassIds);
        (await db.ClassStudents.CountAsync()).Should().Be(membershipCount).And.BeGreaterThan(0);
    }

    [Fact]
    public async Task SeedAsync_WhenTeacherAlreadyHasClassWithSameNormalizedName_ReusesItInsteadOfInserting()
    {
        await using var db = CreateDbContext();
        // Same teacher, names differ only in case/spacing → same NormalizedClassName as the seed classes.
        AddLegacyClass(db, LegacyToan9AId, "toán   9a");
        AddLegacyClass(db, LegacyAnhId, "Anh giao tiếp ĐH");
        AddLegacyClass(db, LegacyToan9BId, " TOÁN 9B ");
        db.ClassStudents.Add(new ClassStudent
        {
            ClassStudentId = SeedConstants.ClassStudentToanS1Id,
            ClassId = LegacyToan9AId,
            StudentId = SeedConstants.Student1ProfileId,
            JoinedAt = SeedConstants.ClassToan9DemoJoinedAtUtc,
            Status = ClassStudentStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        var sut = new ClassSeeder(NullLogger<ClassSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None);

        var classes = await db.Classes.IgnoreQueryFilters().ToListAsync();
        classes.Select(c => c.ClassId).Should().BeEquivalentTo([LegacyToan9AId, LegacyAnhId, LegacyToan9BId]);
        classes.GroupBy(c => (c.TeacherId, c.NormalizedClassName)).Should().OnlyContain(g => g.Count() == 1);

        var memberships = await db.ClassStudents.IgnoreQueryFilters().ToListAsync();
        memberships.Should().OnlyContain(cs =>
            cs.ClassId == LegacyToan9AId || cs.ClassId == LegacyAnhId || cs.ClassId == LegacyToan9BId);
        memberships.Should().ContainSingle(cs =>
            cs.ClassId == LegacyToan9AId && cs.StudentId == SeedConstants.Student1ProfileId);
        memberships.GroupBy(cs => (cs.ClassId, cs.StudentId)).Should().OnlyContain(g => g.Count() == 1);
        memberships.Where(cs => cs.ClassId == LegacyToan9AId)
            .Should().OnlyContain(cs => cs.JoinedAt == SeedConstants.ClassToan9DemoJoinedAtUtc);
    }

    [Fact]
    public async Task SeedAsync_WhenSameNamedClassIsSoftDeleted_InsertsSeedClass()
    {
        await using var db = CreateDbContext();
        AddLegacyClass(db, LegacyToan9AId, "Toán 9A", isDeleted: true);
        await db.SaveChangesAsync();

        await new ClassSeeder(NullLogger<ClassSeeder>.Instance).SeedAsync(db, CancellationToken.None);

        var toan9A = await db.Classes.IgnoreQueryFilters()
            .Where(c => c.NormalizedClassName == "TOÁN 9A")
            .ToListAsync();
        toan9A.Should().HaveCount(2);
        toan9A.Should().ContainSingle(c => !c.IsDeleted && c.ClassId == SeedConstants.ClassToan9Id);
    }

    private static void AddLegacyClass(ApplicationDbContext db, Guid classId, string className, bool isDeleted = false)
    {
        db.Classes.Add(new ClassEntity
        {
            ClassId = classId,
            TeacherId = SeedConstants.TeacherProfileId,
            SubjectId = SeedConstants.SubjectToanId,
            ClassName = className,
            NormalizedClassName = ClassNameNormalizer.Normalize(className),
            GradeLevel = ClassGradeLevels.Grade9,
            Status = ClassStatus.Active.ToString(),
            CreatedAt = DateTime.UtcNow,
            IsDeleted = isDeleted
        });
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
