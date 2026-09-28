using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamPublishServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly TeacherProfile _teacherProfile;

    private readonly Mock<ICurrentUser> _currentUserMock;
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IScheduleRepository> _scheduleRepositoryMock = new();
    private readonly Mock<IExamImportJobRepository> _jobRepositoryMock = new();
    private readonly Mock<IAssignmentRepository> _assignmentRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IObjectStorageService> _objectStorageServiceMock = new();
    private readonly IOptions<ObjectStorageOptions> _storageOptions = Options.Create(new ObjectStorageOptions
    {
        BucketName = "test-bucket"
    });

    private readonly AssignmentService _service;

    public ExamPublishServiceTests()
    {
        _currentUserMock = MockCurrentUser.CreateAuthenticated(_userId);
        _teacherProfile = new TeacherProfile
        {
            TeacherId = _teacherId,
            UserId = _userId
        };

        _userRepositoryMock
            .Setup(u => u.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_teacherProfile);

        var transactionMock = new Mock<IApplicationTransaction>();
        _unitOfWorkMock
            .Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transactionMock.Object);

        _service = AssignmentServiceFactory.Create(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            _assignmentRepositoryMock.Object,
            scheduleRepository: _scheduleRepositoryMock.Object,
            examImportJobRepository: _jobRepositoryMock.Object,
            unitOfWork: _unitOfWorkMock.Object,
            objectStorageService: _objectStorageServiceMock.Object,
            storageOptions: _storageOptions);
    }

    private static PublishExamInput DefaultInput(
        Guid sessionId,
        DateTime? deadline = null,
        int? durationMinutes = 45) =>
        new(
            SessionId: sessionId,
            Deadline: deadline ?? DateTime.UtcNow.AddHours(3),
            DurationMinutes: durationMinutes);

    private static ClassSession ScheduledSession(
        Guid sessionId,
        Guid classId,
        Guid teacherId,
        DateTime? start = null) =>
        new()
        {
            SessionId = sessionId,
            ClassId = classId,
            Class = new ClassEntity { ClassId = classId, TeacherId = teacherId },
            StartDateTime = start ?? DateTime.UtcNow.AddHours(1),
            EndDateTime = DateTime.UtcNow.AddHours(2),
            Status = SessionStatus.Scheduled.ToString()
        };

    private static ExamImportParsedResult SampleAiResult(
        string examName = "Kiểm tra 15 phút Toán",
        int? durationMinutes = 15)
    {
        var q1Id = Guid.NewGuid();
        return new ExamImportParsedResult(
            ExamName: examName,
            Subject: "Toán",
            Grade: "10",
            DurationMinutes: durationMinutes,
            TotalScore: 10.0m,
            Questions:
            [
                new ExamImportParsedQuestion(
                    QuestionId: q1Id,
                    OrderIndex: 1,
                    QuestionType: "MCQ",
                    Content: "2 + 2 = ?",
                    Score: 10.0m,
                    Explanation: null,
                    Choices:
                    [
                        new ExamImportParsedChoice(Guid.NewGuid(), "4", true, 1),
                        new ExamImportParsedChoice(Guid.NewGuid(), "5", false, 2)
                    ],
                    Options: null,
                    ReviewIssues: null)
            ],
            ReviewIssues: []);
    }

    private void SetupVerifiedJobWithSession(
        ExamImportJob job,
        ClassSession session,
        ExamImportParsedResult aiResult)
    {
        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(job.JobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _jobRepositoryMock
            .Setup(j => j.GetCorrectionsByJobIdAsync(job.JobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        _scheduleRepositoryMock
            .Setup(s => s.GetSessionWithDetailsAsync(It.IsAny<Guid>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, CancellationToken _) =>
                id == session.SessionId || id == job.SessionId ? session : null);

        var json = JsonSerializer.Serialize(aiResult);
        _objectStorageServiceMock
            .Setup(s => s.DownloadAsync(job.ResultBucket!, job.ResultKey!, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public async Task PublishExam_VerifiedJob_CreatesAssignmentAndPersistsQuestionsAndChoices()
    {
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var deadline = DateTime.UtcNow.AddHours(4);

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Kiểm tra 15 phút Toán",
            SessionId = sessionId,
            ResultBucket = "result-bucket",
            ResultKey = "result.json",
            Status = ExamImportStatus.Verified
        };

        var session = ScheduledSession(sessionId, classId, _teacherId);
        SetupVerifiedJobWithSession(job, session, SampleAiResult());

        Assignment? capturedAssignment = null;
        _assignmentRepositoryMock
            .Setup(a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((a, _) => capturedAssignment = a);

        var result = await _service.PublishExamAsync(jobId, DefaultInput(sessionId, deadline, 45));

        result.Should().NotBeNull();
        result.JobId.Should().Be(jobId);
        result.ExamName.Should().Be("Kiểm tra 15 phút Toán");
        result.ClassId.Should().Be(classId);
        result.SessionId.Should().Be(sessionId);
        result.Deadline.Should().Be(deadline);
        result.DurationMinutes.Should().Be(45);
        result.QuestionCount.Should().Be(1);
        result.Status.Should().Be(AssignmentStatuses.Published);

        job.Status.Should().Be(ExamImportStatus.Published);
        job.AssignmentId.Should().NotBeNull();

        capturedAssignment.Should().NotBeNull();
        capturedAssignment!.IsExam.Should().BeTrue();
        capturedAssignment.SessionId.Should().Be(sessionId);
        capturedAssignment.Deadline.Should().Be(deadline);
        capturedAssignment.DurationMinutes.Should().Be(45);
        capturedAssignment.Questions.Should().HaveCount(1);
        capturedAssignment.Questions.First().Content.Should().Be("2 + 2 = ?");
        capturedAssignment.Questions.First().Options.Should().HaveCount(2);
        capturedAssignment.Questions.First().Options.First(o => o.IsCorrect).Content.Should().Be("4");

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PublishExam_NullDuration_PersistsNullWithoutFallbackTo45()
    {
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var deadline = DateTime.UtcNow.AddDays(1);

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Đề không giới hạn thời lượng",
            SessionId = sessionId,
            ResultBucket = "result-bucket",
            ResultKey = "result.json",
            Status = ExamImportStatus.Verified
        };

        var session = ScheduledSession(sessionId, classId, _teacherId);
        SetupVerifiedJobWithSession(job, session, SampleAiResult(job.ExamName));

        Assignment? capturedAssignment = null;
        _assignmentRepositoryMock
            .Setup(a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((a, _) => capturedAssignment = a);

        var result = await _service.PublishExamAsync(jobId, DefaultInput(sessionId, deadline, null));

        result.DurationMinutes.Should().BeNull();
        capturedAssignment.Should().NotBeNull();
        capturedAssignment!.DurationMinutes.Should().BeNull();
        capturedAssignment.Deadline.Should().Be(deadline);
    }

    [Fact]
    public async Task PublishExam_ReselectsSessionSameClass_UpdatesClassAndLesson()
    {
        var jobId = Guid.NewGuid();
        var originalSessionId = Guid.NewGuid();
        var selectedSessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Đề chọn lại buổi",
            SessionId = originalSessionId,
            ResultBucket = "result-bucket",
            ResultKey = "result.json",
            Status = ExamImportStatus.Verified
        };

        var originalSession = ScheduledSession(originalSessionId, classId, _teacherId);
        var selectedSession = ScheduledSession(selectedSessionId, classId, _teacherId, DateTime.UtcNow.AddDays(2));
        selectedSession.Lesson = new Lesson { LessonId = lessonId };

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _scheduleRepositoryMock
            .Setup(s => s.GetSessionWithDetailsAsync(originalSessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(originalSession);
        _scheduleRepositoryMock
            .Setup(s => s.GetSessionWithDetailsAsync(selectedSessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(selectedSession);

        var json = JsonSerializer.Serialize(SampleAiResult(job.ExamName));
        _objectStorageServiceMock
            .Setup(s => s.DownloadAsync("result-bucket", "result.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(json)));

        Assignment? capturedAssignment = null;
        _assignmentRepositoryMock
            .Setup(a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((a, _) => capturedAssignment = a);

        var result = await _service.PublishExamAsync(
            jobId,
            DefaultInput(selectedSessionId, DateTime.UtcNow.AddDays(3), 60));

        result.SessionId.Should().Be(selectedSessionId);
        capturedAssignment.Should().NotBeNull();
        capturedAssignment!.SessionId.Should().Be(selectedSessionId);
        capturedAssignment.ClassId.Should().Be(classId);
        capturedAssignment.LessonId.Should().Be(lessonId);
        capturedAssignment.DurationMinutes.Should().Be(60);
    }

    [Fact]
    public async Task PublishExam_SessionWithoutLesson_PersistsSessionIdWithNullLessonId()
    {
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Kiểm tra không có buổi học",
            SessionId = sessionId,
            ResultBucket = "result-bucket",
            ResultKey = "result.json",
            Status = ExamImportStatus.Verified
        };

        var session = ScheduledSession(sessionId, classId, _teacherId);
        session.Lesson = null;
        SetupVerifiedJobWithSession(job, session, SampleAiResult(job.ExamName));

        Assignment? capturedAssignment = null;
        _assignmentRepositoryMock
            .Setup(a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((a, _) => capturedAssignment = a);

        await _service.PublishExamAsync(jobId, DefaultInput(sessionId));

        capturedAssignment.Should().NotBeNull();
        capturedAssignment!.SessionId.Should().Be(sessionId);
        capturedAssignment.LessonId.Should().BeNull();
    }

    [Fact]
    public async Task PublishExam_AlreadyPublished_ReturnsExistingPublishedExamWithoutDuplicate()
    {
        var jobId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var deadline = DateTime.UtcNow.AddDays(1);

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Kiểm tra 15 phút Toán",
            SessionId = sessionId,
            Status = ExamImportStatus.Published,
            AssignmentId = assignmentId
        };

        var existingAssignment = new Assignment
        {
            AssignmentId = assignmentId,
            ClassId = classId,
            SessionId = sessionId,
            Title = "Kiểm tra 15 phút Toán",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            TotalScore = 10.0m,
            Deadline = deadline,
            DurationMinutes = null,
            Questions = [new AssignmentQuestion { QuestionId = Guid.NewGuid() }]
        };

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        _assignmentRepositoryMock
            .Setup(a => a.GetAssignmentByIdAsync(assignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingAssignment);

        var result = await _service.PublishExamAsync(
            jobId,
            DefaultInput(Guid.NewGuid(), DateTime.UtcNow.AddHours(5), 99));

        result.ExamId.Should().Be(assignmentId);
        result.SessionId.Should().Be(sessionId);
        result.Deadline.Should().Be(deadline);
        result.DurationMinutes.Should().BeNull();
        result.QuestionCount.Should().Be(1);

        _assignmentRepositoryMock.Verify(
            a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task PublishExam_ReviewRequiredJob_ThrowsBadRequestExamNotVerified()
    {
        var jobId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            Status = ExamImportStatus.ReviewRequired
        };

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var act = () => _service.PublishExamAsync(jobId, DefaultInput(Guid.NewGuid()));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task PublishExam_OtherTeacher_ThrowsForbiddenException()
    {
        var jobId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = otherTeacherId,
            Status = ExamImportStatus.Verified
        };

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var act = () => _service.PublishExamAsync(jobId, DefaultInput(Guid.NewGuid()));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task PublishExam_SessionOwnedByAnotherTeacher_ThrowsForbidden()
    {
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Đề kiểm tra",
            SessionId = sessionId,
            Status = ExamImportStatus.Verified
        };

        var session = ScheduledSession(sessionId, classId, Guid.NewGuid());

        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _scheduleRepositoryMock
            .Setup(repository => repository.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var act = () => _service.PublishExamAsync(jobId, DefaultInput(sessionId));

        await act.Should().ThrowAsync<ForbiddenException>();
        _assignmentRepositoryMock.Verify(
            repository => repository.AddAssignmentAsync(
                It.IsAny<Assignment>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task PublishExam_SessionDifferentClass_ThrowsSessionClassMismatch()
    {
        var jobId = Guid.NewGuid();
        var originalSessionId = Guid.NewGuid();
        var selectedSessionId = Guid.NewGuid();
        var originalClassId = Guid.NewGuid();
        var otherClassId = Guid.NewGuid();

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Đề kiểm tra",
            SessionId = originalSessionId,
            Status = ExamImportStatus.Verified
        };

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _scheduleRepositoryMock
            .Setup(s => s.GetSessionWithDetailsAsync(originalSessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ScheduledSession(originalSessionId, originalClassId, _teacherId));
        _scheduleRepositoryMock
            .Setup(s => s.GetSessionWithDetailsAsync(selectedSessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ScheduledSession(selectedSessionId, otherClassId, _teacherId));

        var act = () => _service.PublishExamAsync(jobId, DefaultInput(selectedSessionId));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("SESSION_CLASS_MISMATCH");
    }

    [Fact]
    public async Task PublishExam_PastDeadline_ThrowsInvalidDeadline()
    {
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            SessionId = sessionId,
            Status = ExamImportStatus.Verified
        };

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var act = () => _service.PublishExamAsync(
            jobId,
            DefaultInput(sessionId, DateTime.UtcNow.AddMinutes(-5), 45));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_DEADLINE");
    }

    [Fact]
    public async Task PublishExam_InvalidDuration_ThrowsInvalidDuration()
    {
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            SessionId = sessionId,
            Status = ExamImportStatus.Verified
        };

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var act = () => _service.PublishExamAsync(
            jobId,
            DefaultInput(sessionId, DateTime.UtcNow.AddHours(2), 0));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_DURATION");
    }

    [Fact]
    public async Task PublishExam_CompletedSession_ThrowsSessionNotAvailable()
    {
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Đề kiểm tra",
            SessionId = sessionId,
            Status = ExamImportStatus.Verified
        };

        var session = ScheduledSession(sessionId, classId, _teacherId);
        session.Status = SessionStatus.Completed.ToString();

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _scheduleRepositoryMock
            .Setup(s => s.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var act = () => _service.PublishExamAsync(jobId, DefaultInput(sessionId));

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("SESSION_NOT_AVAILABLE");
    }

    [Fact]
    public async Task PublishExam_ConcurrentPublisher_ReturnsCommittedExamIdempotently()
    {
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Concurrent exam",
            SessionId = sessionId,
            ResultBucket = "result-bucket",
            ResultKey = "result.json",
            Status = ExamImportStatus.Verified
        };
        var session = ScheduledSession(sessionId, classId, _teacherId);
        SetupVerifiedJobWithSession(job, session, SampleAiResult("Concurrent exam", 30));

        Assignment? committedAssignment = null;
        _assignmentRepositoryMock
            .Setup(repository => repository.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((assignment, _) => committedAssignment = assignment);
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAssignmentByIdAsync(
                It.IsAny<Guid>(),
                true,
                true,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => committedAssignment);
        _unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TransactionConflictException("stale", new InvalidOperationException()));

        var result = await _service.PublishExamAsync(jobId, DefaultInput(sessionId, durationMinutes: 30));

        result.ExamId.Should().Be(job.AssignmentId!.Value);
        result.QuestionCount.Should().Be(1);
        result.DurationMinutes.Should().Be(30);
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.ClearTrackedChanges(), Times.Once);
    }
}
