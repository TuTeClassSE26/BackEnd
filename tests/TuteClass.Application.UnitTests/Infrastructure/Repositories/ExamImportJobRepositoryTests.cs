using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class ExamImportJobRepositoryTests
{
    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task AddAsync_SavesJobToDatabase_And_GetByIdAsync_RetrievesIt()
    {
        await using var context = CreateDbContext();
        var repository = new ExamImportJobRepository(context);

        var jobId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            ExamName = "Đề Toán Giữa Kỳ 1",
            SubjectId = subjectId,
            GradeId = "Grade10",
            SessionId = sessionId,
            OriginalFileName = "toan10.pdf",
            Status = ExamImportStatus.Queued,
            Progress = 0,
            CurrentStage = "Queued"
        };

        await repository.AddAsync(job);

        var loaded = await repository.GetByIdAsync(jobId, asNoTracking: true);

        loaded.Should().NotBeNull();
        loaded!.JobId.Should().Be(jobId);
        loaded.TeacherId.Should().Be(teacherId);
        loaded.ExamName.Should().Be("Đề Toán Giữa Kỳ 1");
        loaded.SubjectId.Should().Be(subjectId);
        loaded.GradeId.Should().Be("Grade10");
        loaded.SessionId.Should().Be(sessionId);
        loaded.OriginalFileName.Should().Be("toan10.pdf");
        loaded.Status.Should().Be(ExamImportStatus.Queued);
        loaded.Progress.Should().Be(0);
        loaded.CurrentStage.Should().Be("Queued");
        loaded.ErrorCode.Should().BeNull();
        loaded.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public async Task GetByTeacherIdAsync_FiltersCorrectly_AndOrdersByCreatedAtDescending()
    {
        await using var context = CreateDbContext();
        var repository = new ExamImportJobRepository(context);

        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();

        var job1 = new ExamImportJob
        {
            JobId = Guid.NewGuid(),
            TeacherId = teacherId,
            ExamName = "Job 1",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "j1.pdf",
            Status = ExamImportStatus.Queued,
            CreatedAt = DateTime.UtcNow.AddMinutes(-30)
        };

        var job2 = new ExamImportJob
        {
            JobId = Guid.NewGuid(),
            TeacherId = teacherId,
            ExamName = "Job 2",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "j2.pdf",
            Status = ExamImportStatus.Processing,
            CreatedAt = DateTime.UtcNow.AddMinutes(-10)
        };

        var otherJob = new ExamImportJob
        {
            JobId = Guid.NewGuid(),
            TeacherId = otherTeacherId,
            ExamName = "Other Teacher Job",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "other.pdf",
            Status = ExamImportStatus.Queued,
            CreatedAt = DateTime.UtcNow
        };

        var deletedJob = new ExamImportJob
        {
            JobId = Guid.NewGuid(),
            TeacherId = teacherId,
            ExamName = "Deleted Job",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "deleted.pdf",
            Status = ExamImportStatus.Queued,
            IsDeleted = true,
            CreatedAt = DateTime.UtcNow
        };

        await context.ExamImportJobs.AddRangeAsync(job1, job2, otherJob, deletedJob);
        await context.SaveChangesAsync();

        // Query all for teacher
        var allTeacherJobs = await repository.GetByTeacherIdAsync(teacherId);
        allTeacherJobs.Should().HaveCount(2);
        allTeacherJobs[0].JobId.Should().Be(job2.JobId); // newer first
        allTeacherJobs[1].JobId.Should().Be(job1.JobId);

        // Query by status
        var processingJobs = await repository.GetByTeacherIdAsync(teacherId, status: ExamImportStatus.Processing);
        processingJobs.Should().HaveCount(1);
        processingJobs[0].JobId.Should().Be(job2.JobId);
    }

    [Fact]
    public async Task UpdateAsync_UpdatesJobStatusAndErrorDetails()
    {
        await using var context = CreateDbContext();
        var repository = new ExamImportJobRepository(context);

        var jobId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = Guid.NewGuid(),
            ExamName = "Math Test",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "math.pdf",
            Status = ExamImportStatus.Queued
        };

        await repository.AddAsync(job);

        var loaded = await repository.GetByIdAsync(jobId);
        loaded.Should().NotBeNull();
        loaded!.MarkAsFailed("S3_UPLOAD_FAILED", "Connection timeout to S3 bucket");

        await repository.UpdateAsync(loaded);

        var updated = await repository.GetByIdAsync(jobId, asNoTracking: true);
        updated!.Status.Should().Be(ExamImportStatus.Failed);
        updated.ErrorCode.Should().Be("S3_UPLOAD_FAILED");
        updated.ErrorMessage.Should().Be("Connection timeout to S3 bucket");
        updated.CompletedAt.Should().NotBeNull();
    }
}
