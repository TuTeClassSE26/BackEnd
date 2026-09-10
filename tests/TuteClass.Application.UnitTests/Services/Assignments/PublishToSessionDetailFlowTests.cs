using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Time;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

/// <summary>
/// Cross-service flow: Publish exam-import → GET session detail includes the assignment.
/// </summary>
public sealed class PublishToSessionDetailFlowTests
{
    [Fact]
    public async Task PublishExam_ThenGetSessionDetail_ReturnsPublishedAssignmentInAssignments()
    {
        var teacherUserId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var teacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = teacherUserId };
        var teacherUser = new User
        {
            UserId = teacherUserId,
            Role = new Role { RoleName = RoleNames.Teacher },
            TeacherProfile = teacherProfile
        };

        var assignments = new Dictionary<Guid, Assignment>();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            ExamName = "Đề kiểm tra buổi học",
            SessionId = sessionId,
            ResultBucket = "result-bucket",
            ResultKey = "result.json",
            Status = ExamImportStatus.Verified
        };

        var session = new ClassSession
        {
            SessionId = sessionId,
            ClassId = classId,
            Class = new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Toán 9A",
                ClassSettings = new ClassSettings { SessionDurationMinutes = 90 },
                Subject = new Subject { SubjectId = Guid.NewGuid(), SubjectName = "Toán" }
            },
            StartDateTime = DateTime.UtcNow.AddHours(1),
            EndDateTime = DateTime.UtcNow.AddHours(2),
            Status = SessionStatus.Scheduled.ToString(),
            Lesson = new Lesson
            {
                LessonId = Guid.NewGuid(),
                SessionId = sessionId,
                Title = "Buổi demo"
            }
        };

        var aiResult = new ExamImportParsedResult(
            ExamName: "Đề kiểm tra buổi học",
            Subject: "Toán",
            Grade: "9",
            DurationMinutes: 45,
            TotalScore: 10.0m,
            Questions:
            [
                new ExamImportParsedQuestion(
                    QuestionId: Guid.NewGuid(),
                    OrderIndex: 1,
                    QuestionType: "MCQ",
                    Content: "1 + 1 = ?",
                    Score: 10.0m,
                    Explanation: null,
                    Choices:
                    [
                        new ExamImportParsedChoice(Guid.NewGuid(), "2", true, 1),
                        new ExamImportParsedChoice(Guid.NewGuid(), "3", false, 2)
                    ],
                    Options: null,
                    ReviewIssues: null)
            ],
            ReviewIssues: []);

        var userRepoMock = new Mock<IUserRepository>();
        userRepoMock
            .Setup(r => r.GetTeacherProfileByUserIdAsync(teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherProfile);
        userRepoMock
            .Setup(r => r.GetByIdWithProfilesAsync(teacherUserId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherUser);

        var jobRepoMock = new Mock<IExamImportJobRepository>();
        jobRepoMock
            .Setup(r => r.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        jobRepoMock
            .Setup(r => r.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var scheduleRepoMock = new Mock<IScheduleRepository>();
        scheduleRepoMock
            .Setup(r => r.GetSessionWithDetailsAsync(sessionId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var assignmentRepoMock = new Mock<IAssignmentRepository>();
        assignmentRepoMock
            .Setup(r => r.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((assignment, _) =>
                assignments[assignment.AssignmentId] = assignment);
        assignmentRepoMock
            .Setup(r => r.GetPublishedAssignmentProgressBySessionAsync(classId, sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new SessionAssignmentProgressQueryResult(
                assignments.Values
                    .Where(a => a.SessionId == sessionId && a.Status == AssignmentStatuses.Published)
                    .OrderByDescending(a => a.CreatedAt)
                    .ToList(),
                0,
                new Dictionary<Guid, int>()));

        var unitOfWorkMock = new Mock<IUnitOfWork>();
        unitOfWorkMock
            .Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Mock<IApplicationTransaction>().Object);

        var storageMock = new Mock<IObjectStorageService>();
        storageMock
            .Setup(s => s.DownloadAsync("result-bucket", "result.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(aiResult))));

        var currentUser = MockCurrentUser.CreateAuthenticated(teacherUserId);
        var publishService = AssignmentServiceFactory.Create(
            currentUser.Object,
            userRepoMock.Object,
            assignmentRepoMock.Object,
            scheduleRepository: scheduleRepoMock.Object,
            examImportJobRepository: jobRepoMock.Object,
            unitOfWork: unitOfWorkMock.Object,
            objectStorageService: storageMock.Object,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));

        var deadline = DateTime.UtcNow.AddHours(3);
        var published = await publishService.PublishExamAsync(
            jobId,
            new PublishExamInput(SessionId: sessionId, Deadline: deadline, DurationMinutes: 45));

        published.SessionId.Should().Be(sessionId);
        assignments[published.ExamId].SessionId.Should().Be(sessionId);
        assignments[published.ExamId].Status.Should().Be(AssignmentStatuses.Published);

        var clock = Mock.Of<IDateTime>(d => d.UtcNow == DateTime.UtcNow);
        var scheduleService = new ScheduleService(
            scheduleRepoMock.Object,
            Mock.Of<IClassRepository>(),
            userRepoMock.Object,
            unitOfWorkMock.Object,
            assignmentRepoMock.Object,
            new UpdateSessionInputValidator(),
            new UpdateSessionStatusInputValidator(),
            new UpdatePatternInputValidator(clock),
            new ConvertToRecurringInputValidator(),
            currentUser.Object,
            clock,
            new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance,
            Mock.Of<INotificationOutboxWriter>());

        var detail = await scheduleService.GetSessionAsync(sessionId);

        detail.Assignments.Should().ContainSingle();
        var item = detail.Assignments[0];
        item.AssignmentId.Should().Be(published.ExamId);
        item.Title.Should().Be("Đề kiểm tra buổi học");
        item.IsExam.Should().BeTrue();
        item.AssignmentType.Should().Be("Exam");
        item.DurationMinutes.Should().Be(45);
        item.TotalScore.Should().Be(10.0m);
        item.Status.Should().Be(AssignmentStatuses.Published);
        item.Deadline.Should().BeCloseTo(deadline, TimeSpan.FromSeconds(1));
    }
}
