using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class ExamImportReviewSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesReviewRequiredJobWithTotalScoreTenAndUploadsArtifact()
    {
        await using var db = CreateDbContext();
        var storage = new Mock<IObjectStorageService>();
        storage
            .Setup(s => s.UploadAsync(
                It.IsAny<Stream>(),
                "tuteclass-exam-imports",
                It.IsAny<string>(),
                "application/json",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("ok");

        var sut = new ExamImportReviewSeeder(
            storage.Object,
            Options.Create(new ObjectStorageOptions { BucketName = "tuteclass-exam-imports" }),
            NullLogger<ExamImportReviewSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);

        var job = await db.ExamImportJobs.SingleAsync(j => j.JobId == SeedConstants.SeedReviewJobId);
        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        job.AssignmentId.Should().BeNull();
        job.TeacherId.Should().Be(SeedConstants.TeacherProfileId);
        job.SessionId.Should().Be(SeedConstants.ScheduleTestEditableSessionId);
        job.ResultKey.Should().Be(ExamImportStorageKeyHelper.BuildResultKey(SeedConstants.SeedReviewJobId));

        var corrections = await db.ExamImportQuestionCorrections
            .Where(c => c.JobId == job.JobId)
            .ToListAsync();
        corrections.Should().HaveCount(3);
        corrections.Sum(c => c.Score).Should().Be(10.0m);
        corrections.Should().OnlyContain(c => ExamImportScoreRules.IsValidScoreIncrement(c.Score));

        storage.Verify(
            s => s.UploadAsync(
                It.IsAny<Stream>(),
                "tuteclass-exam-imports",
                job.ResultKey!,
                "application/json",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SeedAsync_DoesNotDemotePublishedJob()
    {
        await using var db = CreateDbContext();
        var publishedAssignmentId = Guid.NewGuid();
        db.ExamImportJobs.Add(new ExamImportJob
        {
            JobId = SeedConstants.SeedReviewJobId,
            DocumentId = SeedConstants.SeedReviewDocumentId,
            TeacherId = SeedConstants.TeacherProfileId,
            ExamName = "published seed",
            SubjectId = SeedConstants.SubjectToanId,
            GradeId = ClassGradeLevels.Grade9,
            SessionId = SeedConstants.ScheduleTestEditableSessionId,
            OriginalFileName = "seed.pdf",
            Status = ExamImportStatus.Published,
            AssignmentId = publishedAssignmentId,
            Progress = 100,
            CurrentStage = "published",
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = SeedConstants.TeacherUserId
        });
        await db.SaveChangesAsync();

        var storage = new Mock<IObjectStorageService>();
        storage
            .Setup(s => s.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("ok");

        var sut = new ExamImportReviewSeeder(
            storage.Object,
            Options.Create(new ObjectStorageOptions { BucketName = "tuteclass-exam-imports" }),
            NullLogger<ExamImportReviewSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);

        var job = await db.ExamImportJobs.SingleAsync(j => j.JobId == SeedConstants.SeedReviewJobId);
        job.Status.Should().Be(ExamImportStatus.Published);
        job.AssignmentId.Should().Be(publishedAssignmentId);
        (await db.ExamImportQuestionCorrections.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task SeedAsync_RunTwice_DoesNotDuplicateJobsOrCorrections()
    {
        await using var db = CreateDbContext();
        var storage = new Mock<IObjectStorageService>();
        storage
            .Setup(s => s.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("ok");

        var sut = new ExamImportReviewSeeder(
            storage.Object,
            Options.Create(new ObjectStorageOptions { BucketName = "tuteclass-exam-imports" }),
            NullLogger<ExamImportReviewSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None);

        (await db.ExamImportJobs.CountAsync()).Should().Be(1);
        (await db.ExamImportQuestionCorrections.CountAsync()).Should().Be(3);
        storage.Verify(
            s => s.UploadAsync(
                It.IsAny<Stream>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
