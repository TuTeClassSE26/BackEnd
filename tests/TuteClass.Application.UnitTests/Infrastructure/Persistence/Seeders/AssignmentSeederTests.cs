using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class AssignmentSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesPublishedExamWithoutDraftDuplicate()
    {
        await using var db = CreateDbContext();
        db.ExamImportJobs.Add(CreateSeedReviewJob());
        await db.SaveChangesAsync();

        var sut = new AssignmentSeeder(NullLogger<AssignmentSeeder>.Instance);
        await sut.SeedAsync(db, CancellationToken.None);

        var published = await db.Assignments
            .Include(a => a.Questions)
            .ThenInclude(q => q.Options)
            .SingleAsync(a => a.AssignmentId == SeedConstants.SeedPublishedExamId);
        published.Status.Should().Be(AssignmentStatuses.Published);
        published.SessionId.Should().Be(SeedConstants.ScheduleTestEditableSessionId);
        published.LessonId.Should().Be(SeedConstants.ScheduleTestEditableLessonId);
        published.TotalScore.Should().Be(10.0m);
        published.Questions.Should().HaveCount(3);
        published.Questions.Sum(q => q.Score).Should().Be(10.0m);

        (await db.Assignments.CountAsync(a => !a.IsDeleted)).Should().Be(2);

        var job = await db.ExamImportJobs.SingleAsync(j => j.JobId == SeedConstants.SeedReviewJobId);
        job.AssignmentId.Should().BeNull();
    }

    [Fact]
    public async Task SeedAsync_RepairsMissingSessionIdOnExistingPublishedExam()
    {
        await using var db = CreateDbContext();
        db.Assignments.Add(new Assignment
        {
            AssignmentId = SeedConstants.SeedPublishedExamId,
            ClassId = SeedConstants.ClassToan9Id,
            LessonId = SeedConstants.ScheduleTestEditableLessonId,
            Title = "legacy published without session",
            Status = AssignmentStatuses.Published,
            CreatedByTeacherId = SeedConstants.TeacherProfileId,
            CreatedAt = DateTime.UtcNow,
            SessionId = null
        });
        await db.SaveChangesAsync();

        var sut = new AssignmentSeeder(NullLogger<AssignmentSeeder>.Instance);
        await sut.SeedAsync(db, CancellationToken.None);

        var published = await db.Assignments.SingleAsync(a => a.AssignmentId == SeedConstants.SeedPublishedExamId);
        published.SessionId.Should().Be(SeedConstants.ScheduleTestEditableSessionId);
    }

    [Fact]
    public async Task SeedAsync_SoftDeletesLegacySeedDraftAndUnlinksJob()
    {
        await using var db = CreateDbContext();
        db.ExamImportJobs.Add(CreateSeedReviewJob(assignmentId: SeedConstants.SeedDraftAssignmentId));
        db.Assignments.Add(new Assignment
        {
            AssignmentId = SeedConstants.SeedDraftAssignmentId,
            ClassId = SeedConstants.ClassToan9Id,
            Title = "legacy draft",
            Status = AssignmentStatuses.Draft,
            CreatedByTeacherId = SeedConstants.TeacherProfileId,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var sut = new AssignmentSeeder(NullLogger<AssignmentSeeder>.Instance);
        await sut.SeedAsync(db, CancellationToken.None);

        var draft = await db.Assignments
            .IgnoreQueryFilters()
            .SingleAsync(a => a.AssignmentId == SeedConstants.SeedDraftAssignmentId);
        draft.IsDeleted.Should().BeTrue();

        var job = await db.ExamImportJobs.SingleAsync(j => j.JobId == SeedConstants.SeedReviewJobId);
        job.AssignmentId.Should().BeNull();
    }

    [Fact]
    public async Task SeedAsync_RunTwice_DoesNotDuplicatePublishedExam()
    {
        await using var db = CreateDbContext();
        db.ExamImportJobs.Add(CreateSeedReviewJob());
        await db.SaveChangesAsync();

        var sut = new AssignmentSeeder(NullLogger<AssignmentSeeder>.Instance);
        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None);

        (await db.Assignments.CountAsync(a => !a.IsDeleted)).Should().Be(2);
        (await db.AssignmentQuestions.CountAsync()).Should().Be(8); // 3 MCQ + 5 Essay
        (await db.AssignmentQuestionOptions.CountAsync()).Should().Be(12);
    }

    private static ExamImportJob CreateSeedReviewJob(Guid? assignmentId = null) => new()
    {
        JobId = SeedConstants.SeedReviewJobId,
        DocumentId = SeedConstants.SeedReviewDocumentId,
        TeacherId = SeedConstants.TeacherProfileId,
        ExamName = "seed",
        SubjectId = SeedConstants.SubjectToanId,
        GradeId = ClassGradeLevels.Grade9,
        SessionId = SeedConstants.ScheduleTestEditableSessionId,
        OriginalFileName = "seed.pdf",
        Status = ExamImportStatus.ReviewRequired,
        AssignmentId = assignmentId,
        Progress = 100,
        CurrentStage = "reviewRequired",
        CreatedAt = DateTime.UtcNow,
        CreatedByUserId = SeedConstants.TeacherUserId
    };

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
