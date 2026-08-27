using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class AssignmentSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesPublishedAndDraftMcqExams()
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
        published.Questions.Should().HaveCount(3);

        var draft = await db.Assignments
            .Include(a => a.Questions)
            .SingleAsync(a => a.AssignmentId == SeedConstants.SeedDraftAssignmentId);
        draft.Status.Should().Be(AssignmentStatuses.Draft);
        draft.SessionId.Should().Be(SeedConstants.ScheduleTestEditableSessionId);
        draft.Questions.Should().HaveCount(3);

        var job = await db.ExamImportJobs.SingleAsync(j => j.JobId == SeedConstants.SeedReviewJobId);
        job.AssignmentId.Should().Be(SeedConstants.SeedDraftAssignmentId);
    }

    [Fact]
    public async Task SeedAsync_RunTwice_DoesNotDuplicateData()
    {
        await using var db = CreateDbContext();
        db.ExamImportJobs.Add(CreateSeedReviewJob());
        await db.SaveChangesAsync();

        var sut = new AssignmentSeeder(NullLogger<AssignmentSeeder>.Instance);
        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None);

        (await db.Assignments.CountAsync()).Should().Be(2);
        (await db.AssignmentQuestions.CountAsync()).Should().Be(6);
        (await db.AssignmentQuestionOptions.CountAsync()).Should().Be(24);
    }

    private static ExamImportJob CreateSeedReviewJob() => new()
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
