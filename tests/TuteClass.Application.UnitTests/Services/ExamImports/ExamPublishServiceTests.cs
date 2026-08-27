using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.ExamImports;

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

    private readonly ExamPublishService _service;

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

        _service = new ExamPublishService(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            _scheduleRepositoryMock.Object,
            _jobRepositoryMock.Object,
            _assignmentRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _objectStorageServiceMock.Object,
            _storageOptions,
            NullLogger<ExamPublishService>.Instance);
    }

    [Fact]
    public async Task PublishExam_VerifiedJob_CreatesAssignmentAndPersistsQuestionsAndChoices()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var classId = Guid.NewGuid();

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

        var session = new ClassSession
        {
            SessionId = sessionId,
            ClassId = classId,
            Class = new ClassEntity { ClassId = classId, TeacherId = _teacherId },
            EndDateTime = DateTime.UtcNow.AddHours(2)
        };

        var q1Id = Guid.NewGuid();
        var opt1Id = Guid.NewGuid();
        var opt2Id = Guid.NewGuid();

        var aiResult = new ExamImportParsedResult(
            ExamName: "Kiểm tra 15 phút Toán",
            Subject: "Toán",
            Grade: "10",
            DurationMinutes: 15,
            TotalScore: 10.0m,
            Questions:
            [
                new ExamImportParsedQuestion(
                    QuestionId: q1Id,
                    OrderIndex: 1,
                    QuestionType: "MCQ",
                    Content: "2 + 2 = ?",
                    Score: 5.0m,
                    Explanation: null,
                    Choices:
                    [
                        new ExamImportParsedChoice(opt1Id, "4", true, 1),
                        new ExamImportParsedChoice(opt2Id, "5", false, 2)
                    ],
                    Options: null,
                    ReviewIssues: null)
            ],
            ReviewIssues: []);

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        _scheduleRepositoryMock
            .Setup(s => s.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var json = JsonSerializer.Serialize(aiResult);
        _objectStorageServiceMock
            .Setup(s => s.DownloadAsync("result-bucket", "result.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(Encoding.UTF8.GetBytes(json)));

        Assignment? capturedAssignment = null;
        _assignmentRepositoryMock
            .Setup(a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((a, _) => capturedAssignment = a);

        // Act
        var result = await _service.PublishExamAsync(jobId);

        // Assert
        result.Should().NotBeNull();
        result.JobId.Should().Be(jobId);
        result.ExamName.Should().Be("Kiểm tra 15 phút Toán");
        result.ClassId.Should().Be(classId);
        result.QuestionCount.Should().Be(1);
        result.Status.Should().Be(AssignmentStatuses.Published);

        job.Status.Should().Be(ExamImportStatus.Published);
        job.AssignmentId.Should().NotBeNull();

        capturedAssignment.Should().NotBeNull();
        capturedAssignment!.IsExam.Should().BeTrue();
        capturedAssignment.SessionId.Should().Be(sessionId);
        capturedAssignment.Questions.Should().HaveCount(1);
        capturedAssignment.Questions.First().Content.Should().Be("2 + 2 = ?");
        capturedAssignment.Questions.First().Options.Should().HaveCount(2);
        capturedAssignment.Questions.First().Options.First(o => o.IsCorrect).Content.Should().Be("4");

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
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

        var session = new ClassSession
        {
            SessionId = sessionId,
            ClassId = classId,
            Class = new ClassEntity { ClassId = classId, TeacherId = _teacherId },
            EndDateTime = DateTime.UtcNow.AddHours(2),
            Lesson = null
        };

        var aiResult = new ExamImportParsedResult(
            ExamName: "Kiểm tra không có buổi học",
            Subject: "Toán",
            Grade: "10",
            DurationMinutes: 15,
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

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        _scheduleRepositoryMock
            .Setup(s => s.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var json = JsonSerializer.Serialize(aiResult);
        _objectStorageServiceMock
            .Setup(s => s.DownloadAsync("result-bucket", "result.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(Encoding.UTF8.GetBytes(json)));

        Assignment? capturedAssignment = null;
        _assignmentRepositoryMock
            .Setup(a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((a, _) => capturedAssignment = a);

        await _service.PublishExamAsync(jobId);

        capturedAssignment.Should().NotBeNull();
        capturedAssignment!.SessionId.Should().Be(sessionId);
        capturedAssignment.LessonId.Should().BeNull();
    }

    [Fact]
    public async Task PublishExam_AlreadyPublished_ReturnsExistingPublishedExamWithoutDuplicate()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = _teacherId,
            ExamName = "Kiểm tra 15 phút Toán",
            SessionId = Guid.NewGuid(),
            Status = ExamImportStatus.Published,
            AssignmentId = assignmentId
        };

        var existingAssignment = new Assignment
        {
            AssignmentId = assignmentId,
            ClassId = classId,
            Title = "Kiểm tra 15 phút Toán",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            TotalScore = 10.0m,
            Questions = [new AssignmentQuestion { QuestionId = Guid.NewGuid() }]
        };

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        _assignmentRepositoryMock
            .Setup(a => a.GetAssignmentByIdAsync(assignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingAssignment);

        // Act
        var result = await _service.PublishExamAsync(jobId);

        // Assert
        result.Should().NotBeNull();
        result.ExamId.Should().Be(assignmentId);
        result.QuestionCount.Should().Be(1);

        _assignmentRepositoryMock.Verify(a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PublishExam_ReviewRequiredJob_ThrowsBadRequestExamNotVerified()
    {
        // Arrange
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

        // Act
        var act = () => _service.PublishExamAsync(jobId);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task PublishExam_OtherTeacher_ThrowsForbiddenException()
    {
        // Arrange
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

        // Act
        var act = () => _service.PublishExamAsync(jobId);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task PublishExam_SessionOwnedByAnotherTeacher_ThrowsForbidden()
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
            .Setup(repository => repository.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _scheduleRepositoryMock
            .Setup(repository => repository.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassSession
            {
                SessionId = sessionId,
                Class = new ClassEntity { TeacherId = Guid.NewGuid() }
            });

        var act = () => _service.PublishExamAsync(jobId);

        await act.Should().ThrowAsync<ForbiddenException>();
        _assignmentRepositoryMock.Verify(
            repository => repository.AddAssignmentAsync(
                It.IsAny<Assignment>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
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
        var session = new ClassSession
        {
            SessionId = sessionId,
            ClassId = classId,
            Class = new ClassEntity { ClassId = classId, TeacherId = _teacherId },
            EndDateTime = DateTime.UtcNow.AddHours(1)
        };
        var aiResult = new ExamImportParsedResult("Concurrent exam", "Toán", "10", 30, 1,
            [new ExamImportParsedQuestion(Guid.NewGuid(), 1, "MCQ", "Question", 1, null,
                [
                    new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                    new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                ], null, null)], []);

        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(jobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _scheduleRepositoryMock
            .Setup(repository => repository.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        _objectStorageServiceMock
            .Setup(storage => storage.DownloadAsync("result-bucket", "result.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(aiResult))));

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

        var result = await _service.PublishExamAsync(jobId);

        result.ExamId.Should().Be(job.AssignmentId!.Value);
        result.QuestionCount.Should().Be(1);
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.ClearTrackedChanges(), Times.Once);
    }
}
