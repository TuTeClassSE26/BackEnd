using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Subjects;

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
    public async Task AddAsync_WhenUnitOfWorkSaves_GetByIdAsyncRetrievesJob()
    {
        await using var context = CreateDbContext();
        var repository = new ExamImportJobRepository(context);

        var jobId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        context.Subjects.Add(new Subject { SubjectId = subjectId, SubjectName = "Toán", NormalizedName = "TOAN", Status = "Active" });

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
            CurrentStage = "queued"
        };

        await repository.AddAsync(job);
        await context.SaveChangesAsync();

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
        loaded.CurrentStage.Should().Be("queued");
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
    public async Task Update_WhenUnitOfWorkSaves_UpdatesJobAndRefreshesConcurrencyToken()
    {
        await using var context = CreateDbContext();
        var repository = new ExamImportJobRepository(context);

        var jobId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        context.Subjects.Add(new Subject { SubjectId = subjectId, SubjectName = "Toán", NormalizedName = "TOAN", Status = "Active" });

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = Guid.NewGuid(),
            ExamName = "Math Test",
            SubjectId = subjectId,
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "math.pdf",
            Status = ExamImportStatus.Queued
        };

        await repository.AddAsync(job);
        await context.SaveChangesAsync();

        var loaded = await repository.GetByIdAsync(jobId);
        loaded.Should().NotBeNull();
        var previousConcurrencyToken = loaded!.ConcurrencyToken;
        loaded.MarkAsFailed("S3_UPLOAD_FAILED", "Connection timeout to S3 bucket");

        repository.Update(loaded);
        await context.SaveChangesAsync();

        var updated = await repository.GetByIdAsync(jobId, asNoTracking: true);
        updated!.Status.Should().Be(ExamImportStatus.Failed);
        updated.ErrorCode.Should().Be("S3_UPLOAD_FAILED");
        updated.ErrorMessage.Should().Be("Connection timeout to S3 bucket");
        updated.CompletedAt.Should().NotBeNull();
        updated.ConcurrencyToken.Should().NotBe(previousConcurrencyToken);
    }

    [Fact]
    public async Task AddAsync_WithoutUnitOfWorkSave_DoesNotCommitJob()
    {
        var databaseName = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var jobId = Guid.NewGuid();

        await using (var writeContext = new ApplicationDbContext(options))
        {
            var repository = new ExamImportJobRepository(writeContext);
            await repository.AddAsync(new ExamImportJob
            {
                JobId = jobId,
                TeacherId = Guid.NewGuid(),
                ExamName = "Uncommitted job",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade10,
                SessionId = Guid.NewGuid(),
                OriginalFileName = "source.pdf"
            });

            writeContext.Entry(writeContext.ExamImportJobs.Local.Single()).State
                .Should().Be(EntityState.Added);
        }

        await using var readContext = new ApplicationDbContext(options);
        var readRepository = new ExamImportJobRepository(readContext);
        var persisted = await readRepository.GetByIdAsync(jobId, asNoTracking: true);

        persisted.Should().BeNull();
    }

    [Fact]
    public async Task GetDraftsByClassIdAsync_ReturnsOnlyReviewRequiredAndVerifiedForTeacherOrderedByCreatedAtDesc()
    {
        await using var context = CreateDbContext();
        var repository = new ExamImportJobRepository(context);

        var teacherId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var otherClassId = Guid.NewGuid();
        var sessionInClass = Guid.NewGuid();
        var otherSessionInClass = Guid.NewGuid();
        var sessionOtherClass = Guid.NewGuid();

        context.ClassSessions.AddRange(
            new ClassSession { SessionId = sessionInClass, ClassId = classId },
            new ClassSession { SessionId = otherSessionInClass, ClassId = classId },
            new ClassSession { SessionId = sessionOtherClass, ClassId = otherClassId });

        var newest = new ExamImportJob
        {
            JobId = Guid.NewGuid(),
            TeacherId = teacherId,
            ExamName = "Verified newest",
            SubjectId = Guid.NewGuid(),
            GradeId = ClassGradeLevels.Grade10,
            SessionId = sessionInClass,
            OriginalFileName = "a.pdf",
            Status = ExamImportStatus.Verified,
            CreatedAt = DateTime.UtcNow.AddHours(-1)
        };
        var olderReview = new ExamImportJob
        {
            JobId = Guid.NewGuid(),
            TeacherId = teacherId,
            ExamName = "Review older",
            SubjectId = Guid.NewGuid(),
            GradeId = ClassGradeLevels.Grade10,
            SessionId = otherSessionInClass,
            OriginalFileName = "b.pdf",
            Status = ExamImportStatus.ReviewRequired,
            CreatedAt = DateTime.UtcNow.AddHours(-3)
        };

        context.ExamImportJobs.AddRange(
            newest,
            olderReview,
            new ExamImportJob
            {
                JobId = Guid.NewGuid(),
                TeacherId = teacherId,
                ExamName = "Published",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade10,
                SessionId = sessionInClass,
                OriginalFileName = "c.pdf",
                Status = ExamImportStatus.Published,
                CreatedAt = DateTime.UtcNow
            },
            new ExamImportJob
            {
                JobId = Guid.NewGuid(),
                TeacherId = teacherId,
                ExamName = "Processing",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade10,
                SessionId = sessionInClass,
                OriginalFileName = "d.pdf",
                Status = ExamImportStatus.Processing,
                CreatedAt = DateTime.UtcNow
            },
            new ExamImportJob
            {
                JobId = Guid.NewGuid(),
                TeacherId = otherTeacherId,
                ExamName = "Other teacher",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade10,
                SessionId = sessionInClass,
                OriginalFileName = "e.pdf",
                Status = ExamImportStatus.ReviewRequired,
                CreatedAt = DateTime.UtcNow
            },
            new ExamImportJob
            {
                JobId = Guid.NewGuid(),
                TeacherId = teacherId,
                ExamName = "Other class",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade10,
                SessionId = sessionOtherClass,
                OriginalFileName = "f.pdf",
                Status = ExamImportStatus.ReviewRequired,
                CreatedAt = DateTime.UtcNow
            });

        await context.SaveChangesAsync();

        var drafts = await repository.GetDraftsByClassIdAsync(classId, teacherId);

        drafts.Select(job => job.JobId).Should().Equal(newest.JobId, olderReview.JobId);
    }
}
