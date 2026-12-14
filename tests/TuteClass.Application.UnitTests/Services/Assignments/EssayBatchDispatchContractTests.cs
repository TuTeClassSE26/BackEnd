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
        var snapshots = new List<OutboxMessage>();
        var outbox = new Mock<IOutboxRepository>();
        outbox.Setup(x => x.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboxMessage, CancellationToken>((message, _) =>
                (message.EventType == EssayBatchJobSnapshot.OutboxEventType ? snapshots : messages).Add(message))
            .Returns(Task.CompletedTask);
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
        // The durable snapshot names every queued submission job, so progress survives an API restart.
        var snapshot = EssayBatchJobSnapshot.Parse(Assert.Single(snapshots))!;
        Assert.Equal(result.TrackingJobId.ToString(), snapshots[0].AggregateId);
        Assert.True(jobIds.SetEquals(snapshot.Attempts.Select(a => a.JobId)));
        Assert.Equal(OutboxMessageStatus.Published, snapshots[0].Status);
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

    [Fact]
    public async Task Batch_RefusesWhileEarlierJobsStillRun_ButRegradeSupersedes()
    {
        var userId = Guid.NewGuid();
        var teacher = new TeacherProfile();
        var classroom = new ClassEntity { TeacherId = teacher.TeacherId };
        var assignment = new Assignment { ClassId = classroom.ClassId };
        var question = new AssignmentQuestion { Rubric = """{"steps":[{"stepNumber":1,"description":"d","maxScore":5}]}""", QuestionType = "ESSAY", Content = "Q", Score = 5m };
        assignment.Questions.Add(question);
        var attempt = new AssignmentAttempt { AssignmentId = assignment.AssignmentId, Status = AttemptStatuses.Submitted };
        attempt.StudentAnswers.Add(new StudentAnswer { QuestionId = question.QuestionId, AnswerText = "Student solution" });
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
        var runningJob = Guid.NewGuid();
        var outbox = new Mock<IOutboxRepository>();
        outbox.Setup(x => x.GetByAggregateAsync("EssayGradingRequested", attempt.AttemptId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OutboxMessage { CreatedAt = DateTime.UtcNow.AddMinutes(-1),
                Payload = JsonSerializer.Serialize(new { job_id = runningJob.ToString() }) });
        var added = new List<OutboxMessage>();
        outbox.Setup(x => x.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboxMessage, CancellationToken>((message, _) => added.Add(message)).Returns(Task.CompletedTask);
        var processed = new Mock<IProcessedEventRepository>();
        processed.Setup(x => x.GetByJobIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ProcessedEvent>());
        var service = AssignmentServiceFactory.Create(current.Object, users.Object, assignments.Object,
            classRepository: classes.Object, outboxRepository: outbox.Object,
            essayGradingAiClient: Mock.Of<IEssayGradingAiClient>(MockBehavior.Strict), processedEventRepository: processed.Object);

        var conflict = await Assert.ThrowsAsync<TuteClass.Application.Common.Exceptions.ConflictException>(() =>
            service.BatchGradeClassWithAiAsync(assignment.AssignmentId));
        Assert.Equal("BATCH_GRADING_IN_PROGRESS", conflict.Code);
        Assert.Empty(added);

        await service.BatchGradeClassWithAiAsync(assignment.AssignmentId, supersedeInFlight: true);
        Assert.Contains(added, m => m.EventType == "EssayGradingRequested");

        // Once the running job has answered, a plain re-run is allowed again.
        added.Clear();
        processed.Setup(x => x.GetByJobIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new ProcessedEvent { JobId = runningJob, EventType = EssayBatchJobSnapshot.CompletedEventType } });
        await service.BatchGradeClassWithAiAsync(assignment.AssignmentId);
        Assert.Contains(added, m => m.EventType == "EssayGradingRequested");
    }

    [Fact]
    public async Task Batch_SkipsAttemptsWithPublishedGrades_WithWarning()
    {
        var userId = Guid.NewGuid();
        var teacher = new TeacherProfile();
        var classroom = new ClassEntity { TeacherId = teacher.TeacherId };
        var assignment = new Assignment { ClassId = classroom.ClassId };
        var question = new AssignmentQuestion { Rubric = """{"steps":[{"stepNumber":1,"description":"d","maxScore":5}]}""", QuestionType = "ESSAY", Content = "Q", Score = 5m };
        assignment.Questions.Add(question);
        var published = new AssignmentAttempt { AssignmentId = assignment.AssignmentId, Status = AttemptStatuses.Graded, GradesPublishedAt = DateTime.UtcNow };
        var open = new AssignmentAttempt { AssignmentId = assignment.AssignmentId, Status = AttemptStatuses.Submitted };
        foreach (var attempt in new[] { published, open })
            attempt.StudentAnswers.Add(new StudentAnswer { QuestionId = question.QuestionId, AnswerText = "Student solution" });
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
            .ReturnsAsync(new[] { published, open });
        var added = new List<OutboxMessage>();
        var outbox = new Mock<IOutboxRepository>();
        outbox.Setup(x => x.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboxMessage, CancellationToken>((message, _) => added.Add(message)).Returns(Task.CompletedTask);
        var service = AssignmentServiceFactory.Create(current.Object, users.Object, assignments.Object,
            classRepository: classes.Object, outboxRepository: outbox.Object,
            essayGradingAiClient: Mock.Of<IEssayGradingAiClient>(MockBehavior.Strict));

        var result = await service.BatchGradeClassWithAiAsync(assignment.AssignmentId);

        var queued = Assert.Single(added, m => m.EventType == "EssayGradingRequested");
        Assert.Equal(open.AttemptId.ToString(), queued.AggregateId);
        Assert.Contains("đã công bố điểm", result.WarningMessage);
    }

    [Fact]
    public async Task Batch_ScalesStaleRubricToQuestionScore()
    {
        var userId = Guid.NewGuid();
        var teacher = new TeacherProfile();
        var classroom = new ClassEntity { TeacherId = teacher.TeacherId };
        var assignment = new Assignment { ClassId = classroom.ClassId };
        var question = new AssignmentQuestion { Rubric = """{"steps":[{"stepNumber":1,"description":"d","maxScore":5}]}""", QuestionType = "ESSAY", Content = "Q", Score = 10m };
        assignment.Questions.Add(question);
        var published = new AssignmentAttempt { AssignmentId = assignment.AssignmentId, Status = AttemptStatuses.Graded, GradesPublishedAt = DateTime.UtcNow };
        var open = new AssignmentAttempt { AssignmentId = assignment.AssignmentId, Status = AttemptStatuses.Submitted };
        foreach (var attempt in new[] { published, open })
            attempt.StudentAnswers.Add(new StudentAnswer { QuestionId = question.QuestionId, AnswerText = "Student solution" });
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
            .ReturnsAsync(new[] { published, open });
        var added = new List<OutboxMessage>();
        var outbox = new Mock<IOutboxRepository>();
        outbox.Setup(x => x.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboxMessage, CancellationToken>((message, _) => added.Add(message)).Returns(Task.CompletedTask);
        var service = AssignmentServiceFactory.Create(current.Object, users.Object, assignments.Object,
            classRepository: classes.Object, outboxRepository: outbox.Object,
            essayGradingAiClient: Mock.Of<IEssayGradingAiClient>(MockBehavior.Strict));

        var result = await service.BatchGradeClassWithAiAsync(assignment.AssignmentId);

        var queued = Assert.Single(added, m => m.EventType == "EssayGradingRequested");
        // The rubric still totals 5 from before the question became worth 10: grading uses 10.
        Assert.Contains("\"max_score\":10", queued.Payload);
        Assert.DoesNotContain("\"max_score\":5", queued.Payload);
        Assert.Equal("""{"steps":[{"stepNumber":1,"description":"d","maxScore":5}]}""", question.Rubric);
        Assert.Equal(1, result.TotalSubmissionsQueued);
    }
}
