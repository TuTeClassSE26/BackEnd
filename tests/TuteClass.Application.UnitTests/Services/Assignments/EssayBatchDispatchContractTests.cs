using System.Text.Json;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class EssayBatchDispatchContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Batch_QueuesValidSubmissionsAndSkipsBlankWorkWithWarning(bool blankAnswer)
    {
        var userId = Guid.NewGuid();
        var teacher = new TeacherProfile();
        var classroom = new ClassEntity { TeacherId = teacher.TeacherId };
        var assignment = new Assignment { ClassId = classroom.ClassId };
        assignment.Questions.Add(new AssignmentQuestion { Rubric = """{"steps":[{"stepNumber":1,"description":"d","maxScore":5}]}""", QuestionType = "ESSAY", Content = "First", Score = 5m });
        assignment.Questions.Add(new AssignmentQuestion { Rubric = """{"steps":[{"stepNumber":1,"description":"d","maxScore":5}]}""", QuestionType = "ESSAY", Content = "Second", Score = 5m });
        var attempts = new[] { AttemptStatuses.Submitted, AttemptStatuses.Graded, AttemptStatuses.InProgress }
            .Select(status => new AssignmentAttempt { AssignmentId = assignment.AssignmentId, Status = status }).ToList();
        foreach (var attempt in attempts.Take(2))
            foreach (var question in assignment.Questions)
                attempt.StudentAnswers.Add(new StudentAnswer
                {
                    QuestionId = question.QuestionId,
                    AnswerText = blankAnswer && attempt == attempts[1] ? "   " : "Student solution"
                });
        var current = new Mock<ICurrentUser>();
        current.SetupGet(x => x.IsAuthenticated).Returns(true);
        current.SetupGet(x => x.UserId).Returns(userId);
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(teacher);
        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(classroom);
        var assignments = new Mock<IAssignmentRepository>();
        assignments.Setup(x => x.GetAssignmentByIdAsync(assignment.AssignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        assignments.Setup(x => x.GetAttemptsByAssignmentIdAsync(assignment.AssignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempts);
        var messages = new List<OutboxMessage>();
        var outbox = new Mock<IOutboxRepository>();
        outbox.Setup(x => x.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboxMessage, CancellationToken>((message, _) => messages.Add(message)).Returns(Task.CompletedTask);
        var work = new Mock<IUnitOfWork>();
        var service = AssignmentServiceFactory.Create(current.Object, users.Object, assignments.Object,
            classRepository: classes.Object, outboxRepository: outbox.Object, unitOfWork: work.Object,
            essayGradingAiClient: Mock.Of<IEssayGradingAiClient>(MockBehavior.Strict));

        if (blankAnswer)
        {
            // A blank/unreadable student is skipped and reported; the rest of the class is still queued.
            var partial = await service.BatchGradeClassWithAiAsync(assignment.AssignmentId);
            Assert.Single(messages);
            Assert.Equal(attempts[0].AttemptId.ToString(), messages[0].AggregateId);
            Assert.Equal(2, partial.SkippedUnreadableAnswers.Count);
            Assert.All(partial.SkippedUnreadableAnswers, x => Assert.Equal(attempts[1].AttemptId, x.AttemptId));
            Assert.False(string.IsNullOrEmpty(partial.WarningMessage));
            work.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            return;
        }
        var result = await service.BatchGradeClassWithAiAsync(assignment.AssignmentId);

        Assert.Equal(2, messages.Count);
        var submissionIds = new HashSet<Guid>();
        var jobIds = new HashSet<Guid>();
        var questionIds = assignment.Questions.Select(q => q.QuestionId).ToHashSet();
        foreach (var message in messages)
        {
            Assert.Equal("EssayGradingRequested", message.EventType);
            using var json = JsonDocument.Parse(message.Payload);
            var payload = json.RootElement;
            Assert.Equal(1, payload.GetProperty("schema_version").GetInt32());
            Assert.Equal("ai.essay.grading", payload.GetProperty("job_type").GetString());
            Assert.Equal(assignment.AssignmentId, payload.GetProperty("assignment_id").GetGuid());
            var submissionId = payload.GetProperty("submission_id").GetGuid();
            Assert.Equal(submissionId.ToString(), message.AggregateId);
            Assert.True(submissionIds.Add(submissionId));
            Assert.True(jobIds.Add(payload.GetProperty("job_id").GetGuid()));
            Assert.True(questionIds.SetEquals(payload.GetProperty("questions").EnumerateArray()
                .Select(q => q.GetProperty("question_id").GetGuid())));
            foreach (var question in payload.GetProperty("questions").EnumerateArray())
                Assert.Equal(submissionId, question.GetProperty("student_work").GetProperty("submission_id").GetGuid());
        }
        Assert.True(submissionIds.SetEquals(attempts.Take(2).Select(a => a.AttemptId)));
        Assert.Equal(2, EssayBatchJobTracker.Get(result.TrackingJobId)!.TotalCount);
        work.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Batch_SkipsQuestionsWithoutRubric_WithWarning_AndNoAiOrError()
    {
        var userId = Guid.NewGuid();
        var teacher = new TeacherProfile();
        var classroom = new ClassEntity { TeacherId = teacher.TeacherId };
        var assignment = new Assignment { ClassId = classroom.ClassId };
        assignment.Questions.Add(new AssignmentQuestion { QuestionType = "ESSAY", Content = "NoRubric", Score = 5m });
        var attempt = new AssignmentAttempt { AssignmentId = assignment.AssignmentId, Status = AttemptStatuses.Submitted };
        var current = new Mock<ICurrentUser>();
        current.SetupGet(x => x.IsAuthenticated).Returns(true);
        current.SetupGet(x => x.UserId).Returns(userId);
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(teacher);
        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(classroom);
        var assignments = new Mock<IAssignmentRepository>();
        assignments.Setup(x => x.GetAssignmentByIdAsync(assignment.AssignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        assignments.Setup(x => x.GetAttemptsByAssignmentIdAsync(assignment.AssignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { attempt });
        var outbox = new Mock<IOutboxRepository>(MockBehavior.Strict);
        var service = AssignmentServiceFactory.Create(current.Object, users.Object, assignments.Object,
            classRepository: classes.Object, outboxRepository: outbox.Object,
            essayGradingAiClient: Mock.Of<IEssayGradingAiClient>(MockBehavior.Strict));

        var result = await service.BatchGradeClassWithAiAsync(assignment.AssignmentId);

        Assert.Equal(0, result.TotalSubmissionsQueued);
        Assert.Equal(1, result.SkippedQuestionCount);
        Assert.False(string.IsNullOrWhiteSpace(result.WarningMessage));
    }

    [Fact]
    public async Task Batch_IgnoresDeletedEssayQuestions_NoAiNoWarning()
    {
        var userId = Guid.NewGuid();
        var teacher = new TeacherProfile();
        var classroom = new ClassEntity { TeacherId = teacher.TeacherId };
        var assignment = new Assignment { ClassId = classroom.ClassId };
        assignment.Questions.Add(new AssignmentQuestion { QuestionType = "ESSAY", Content = "Removed", Score = 5m, IsDeleted = true });
        var attempt = new AssignmentAttempt { AssignmentId = assignment.AssignmentId, Status = AttemptStatuses.Submitted };
        var current = new Mock<ICurrentUser>();
        current.SetupGet(x => x.IsAuthenticated).Returns(true);
        current.SetupGet(x => x.UserId).Returns(userId);
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(teacher);
        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(classroom);
        var assignments = new Mock<IAssignmentRepository>();
        assignments.Setup(x => x.GetAssignmentByIdAsync(assignment.AssignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        assignments.Setup(x => x.GetAttemptsByAssignmentIdAsync(assignment.AssignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { attempt });
        var service = AssignmentServiceFactory.Create(current.Object, users.Object, assignments.Object,
            classRepository: classes.Object, outboxRepository: new Mock<IOutboxRepository>(MockBehavior.Strict).Object,
            essayGradingAiClient: Mock.Of<IEssayGradingAiClient>(MockBehavior.Strict));

        var result = await service.BatchGradeClassWithAiAsync(assignment.AssignmentId);

        Assert.Equal(0, result.TotalSubmissionsQueued);
        Assert.Equal(0, result.SkippedQuestionCount);
        Assert.True(string.IsNullOrWhiteSpace(result.WarningMessage));
    }
}
