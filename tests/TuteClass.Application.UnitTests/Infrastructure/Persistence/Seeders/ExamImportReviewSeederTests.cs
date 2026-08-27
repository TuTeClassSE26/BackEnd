using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class ExamImportReviewSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesReviewRequiredJobAndUploadsArtifact()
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
        job.TeacherId.Should().Be(SeedConstants.TeacherProfileId);
        job.SessionId.Should().Be(SeedConstants.ScheduleTestEditableSessionId);
        job.ResultKey.Should().Be(ExamImportStorageKeyHelper.BuildResultKey(SeedConstants.SeedReviewJobId));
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
    public async Task SeedAsync_RunTwice_DoesNotDuplicateJobs()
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
