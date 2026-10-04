using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class AssignmentRepositoryTests
{
    [Fact]
    public async Task GetAttemptsWithDetailsLoadsAnswerImagesForBatchOcr()
    {
        await using var context = CreateDbContext();
        var assignmentId = Guid.NewGuid();
        var attempt = new AssignmentAttempt {
            AssignmentId = assignmentId, Student = new() { User = new() { FullName = "Student", Email = "student@test.local" } }
        };
        var answer = new StudentAnswer { AnswerText = "", QuestionId = Guid.NewGuid() };
        answer.Attachments.Add(new StudentAnswerAttachment {
            FileName = "answer.png", OriginalName = "answer.png", ContentType = "image/png", ObjectKey = "answers/image.png"
        });
        attempt.StudentAnswers.Add(answer);
        context.AssignmentAttempts.Add(attempt);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var attempts = await new AssignmentRepository(context).GetAttemptsByAssignmentIdAsync(assignmentId, true);
        attempts.Single().StudentAnswers.Single().Attachments.Single().ObjectKey.Should().Be("answers/image.png");
    }

    [Fact]
    public async Task GetTeacherAssignmentsByClassAsync_LinksReviewRequiredJobByAssignmentId()
    {
        await using var context = CreateDbContext();
        var repository = new AssignmentRepository(context);

        var classId = Guid.NewGuid();
        var draftId = Guid.NewGuid();
        var reviewJobId = Guid.NewGuid();
        var publishedJobId = Guid.NewGuid();
        var otherAssignmentId = Guid.NewGuid();

        context.Assignments.Add(new Assignment
        {
            AssignmentId = draftId,
            ClassId = classId,
            Title = "Draft",
            Status = AssignmentStatuses.Draft,
            CreatedAt = DateTime.UtcNow
        });

        context.ExamImportJobs.AddRange(
            new ExamImportJob
            {
                JobId = reviewJobId,
                TeacherId = Guid.NewGuid(),
                ExamName = "Review",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade9,
                SessionId = Guid.NewGuid(),
                OriginalFileName = "review.pdf",
                Status = ExamImportStatus.ReviewRequired,
                AssignmentId = draftId
            },
            new ExamImportJob
            {
                JobId = publishedJobId,
                TeacherId = Guid.NewGuid(),
                ExamName = "Published job for other assignment",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade9,
                SessionId = Guid.NewGuid(),
                OriginalFileName = "published.pdf",
                Status = ExamImportStatus.Published,
                AssignmentId = otherAssignmentId
            });

        await context.SaveChangesAsync();

        var result = await repository.GetTeacherAssignmentsByClassAsync(classId);

        result.Assignments.Should().ContainSingle(a => a.AssignmentId == draftId);
        result.ImportJobIdByAssignmentId.Should().ContainKey(draftId)
            .WhoseValue.Should().Be(reviewJobId);
        result.ImportJobIdByAssignmentId.Values.Should().NotContain(publishedJobId);
    }

    [Fact]
    public async Task GetPublishedAssignmentProgressBySessionAsync_ReturnsPublishedAssignmentsAndSubmissionProgress()
    {
        await using var context = CreateDbContext();
        var repository = new AssignmentRepository(context);

        var sessionId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var newer = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = classId,
            SessionId = sessionId,
            Title = "Newer",
            Status = AssignmentStatuses.Published,
            CreatedAt = DateTime.UtcNow.AddHours(-1)
        };
        var older = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = classId,
            SessionId = sessionId,
            Title = "Older",
            Status = AssignmentStatuses.Published,
            CreatedAt = DateTime.UtcNow.AddHours(-3)
        };

        context.Assignments.AddRange(
            newer,
            older,
            new Assignment
            {
                AssignmentId = Guid.NewGuid(),
                ClassId = classId,
                SessionId = sessionId,
                Title = "Draft",
                Status = AssignmentStatuses.Draft,
                CreatedAt = DateTime.UtcNow
            },
            new Assignment
            {
                AssignmentId = Guid.NewGuid(),
                ClassId = classId,
                SessionId = sessionId,
                Title = "Closed",
                Status = AssignmentStatuses.Closed,
                CreatedAt = DateTime.UtcNow
            },
            new Assignment
            {
                AssignmentId = Guid.NewGuid(),
                ClassId = classId,
                SessionId = otherSessionId,
                Title = "Other session",
                Status = AssignmentStatuses.Published,
                CreatedAt = DateTime.UtcNow
            });

        var submittedStudentId = Guid.NewGuid();
        context.ClassStudents.AddRange(
            new ClassStudent { ClassId = classId, StudentId = submittedStudentId, Status = ClassStudentStatus.Active.ToString() },
            new ClassStudent { ClassId = classId, StudentId = Guid.NewGuid(), Status = ClassStudentStatus.Active.ToString() },
            new ClassStudent { ClassId = classId, StudentId = Guid.NewGuid(), Status = "Inactive" });
        context.AssignmentAttempts.AddRange(
            new AssignmentAttempt { AssignmentId = newer.AssignmentId, StudentId = submittedStudentId, Status = AttemptStatuses.Submitted },
            new AssignmentAttempt { AssignmentId = newer.AssignmentId, StudentId = submittedStudentId, Status = AttemptStatuses.Graded },
            new AssignmentAttempt { AssignmentId = newer.AssignmentId, StudentId = Guid.NewGuid(), Status = AttemptStatuses.InProgress },
            new AssignmentAttempt { AssignmentId = older.AssignmentId, StudentId = Guid.NewGuid(), Status = AttemptStatuses.Expired });

        await context.SaveChangesAsync();

        var result = await repository.GetPublishedAssignmentProgressBySessionAsync(classId, sessionId);

        result.Assignments.Select(a => a.AssignmentId).Should().Equal(newer.AssignmentId, older.AssignmentId);
        result.TotalStudentCount.Should().Be(2);
        result.SubmittedCountByAssignmentId[newer.AssignmentId].Should().Be(1);
        result.SubmittedCountByAssignmentId[older.AssignmentId].Should().Be(1);
    }


    [Fact]
    public async Task GetAssignmentByRubricId_FindsDraftWithExactCaseInsensitiveIdAndTracking()
    {
        await using var context = CreateDbContext();
        var rubricId = Guid.NewGuid();
        var assignment = new Assignment { Title = "Draft", Status = AssignmentStatuses.Draft,
            Class = new ClassEntity { ClassName = "Class", NormalizedClassName = "CLASS", GradeLevel = "Grade10", FeeType = "FREE", Status = "Active" },
            Questions = [new AssignmentQuestion { Content = "Essay", QuestionType = "ESSAY", Rubric = "{\"RubricId\":\"" + rubricId.ToString().ToUpperInvariant() + "\"}" }] };
        context.Assignments.Add(assignment);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var repository = new AssignmentRepository(context);
        var result = await repository.GetAssignmentByRubricIdAsync(rubricId);
        result.Should().NotBeNull();
        result!.AssignmentId.Should().Be(assignment.AssignmentId);
        result.Questions.Single().Rubric = "Updated";
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        (await context.AssignmentQuestions.SingleAsync()).Rubric.Should().Be("Updated");
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
