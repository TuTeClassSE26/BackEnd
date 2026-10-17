using FluentAssertions;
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

public sealed class AssignmentServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Guid _classId = Guid.NewGuid();
    private readonly TeacherProfile _teacherProfile;

    private readonly Mock<ICurrentUser> _currentUserMock;
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IClassRepository> _classRepositoryMock = new();
    private readonly Mock<IAssignmentRepository> _assignmentRepositoryMock = new();
    private readonly AssignmentService _service;

    public AssignmentServiceTests()
    {
        _currentUserMock = MockCurrentUser.CreateAuthenticated(_userId);
        _teacherProfile = new TeacherProfile
        {
            TeacherId = _teacherId,
            UserId = _userId
        };

        _userRepositoryMock
            .Setup(repository => repository.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_teacherProfile);

        _classRepositoryMock
            .Setup(repository => repository.GetByIdAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = _classId,
                TeacherId = _teacherId
            });

        _service = AssignmentServiceFactory.Create(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            _assignmentRepositoryMock.Object,
            classRepository: _classRepositoryMock.Object);
    }

    [Fact]
    public async Task GetTeacherAssignmentsByClassAsync_EmptyClass_ReturnsEmptyList()
    {
        _assignmentRepositoryMock
            .Setup(repository => repository.GetTeacherAssignmentsByClassAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherAssignmentListQueryResult(
                [],
                0,
                new Dictionary<Guid, TeacherAssignmentAttemptStats>(),
                new Dictionary<Guid, Guid>()));

        var result = await _service.GetTeacherAssignmentsByClassAsync(_classId);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetTeacherAssignmentsByClassAsync_ReturnsAssignmentsWithCountsAndSession()
    {
        var assignmentId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            ClassId = _classId,
            SessionId = sessionId,
            Title = "Đề kiểm tra Toán",
            AssignmentType = "Exam",
            IsExam = true,
            Description = "Đề thi chính thức",
            Deadline = DateTime.UtcNow.AddDays(1),
            DurationMinutes = 45,
            AllowLateSubmission = false,
            Status = AssignmentStatuses.Published,
            Session = new ClassSession
            {
                SessionId = sessionId,
                StartDateTime = DateTime.UtcNow,
                EndDateTime = DateTime.UtcNow.AddHours(2),
                Status = SessionStatus.Scheduled.ToString()
            }
        };

        _assignmentRepositoryMock
            .Setup(repository => repository.GetTeacherAssignmentsByClassAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherAssignmentListQueryResult(
                [assignment],
                TotalStudentCount: 23,
                new Dictionary<Guid, TeacherAssignmentAttemptStats>
                {
                    [assignmentId] = new TeacherAssignmentAttemptStats(SubmittedCount: 5, NeedsGradingCount: 2)
                },
                new Dictionary<Guid, Guid>()));

        var result = await _service.GetTeacherAssignmentsByClassAsync(_classId);

        result.Should().HaveCount(1);
        result[0].AssignmentId.Should().Be(assignmentId);
        result[0].SessionId.Should().Be(sessionId);
        result[0].Status.Should().Be(AssignmentStatuses.Published);
        result[0].SubmittedCount.Should().Be(5);
        result[0].TotalStudentCount.Should().Be(23);
        result[0].NeedsGradingCount.Should().Be(2);
        result[0].ImportJobId.Should().BeNull();
        result[0].Session.Should().NotBeNull();
        result[0].Session!.SessionId.Should().Be(sessionId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Hàm số")]
    public async Task GetTeacherAssignmentsByClassAsync_MapsLessonTitle(string title)
    {
        var lessonId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = _classId,
            Title = "Bài tập",
            Session = new ClassSession
            {
                SessionId = Guid.NewGuid(),
                Lesson = new Lesson { LessonId = lessonId, Title = title }
            }
        };
        _assignmentRepositoryMock
            .Setup(repository => repository.GetTeacherAssignmentsByClassAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherAssignmentListQueryResult(
                [assignment], 0,
                new Dictionary<Guid, TeacherAssignmentAttemptStats>(),
                new Dictionary<Guid, Guid>()));

        var result = await _service.GetTeacherAssignmentsByClassAsync(_classId);

        result.Should().ContainSingle();
        result[0].Session!.Lesson!.LessonId.Should().Be(lessonId);
        result[0].Session!.Lesson!.Title.Should().Be(string.IsNullOrWhiteSpace(title) ? null : title);
    }

    [Fact]
    public async Task GetTeacherAssignmentsByClassAsync_MapsImportJobIdWhenLinked()
    {
        var assignmentId = Guid.NewGuid();
        var importJobId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            ClassId = _classId,
            Title = "Nháp — Ôn tập",
            AssignmentType = "Exam",
            IsExam = true,
            Status = AssignmentStatuses.Draft
        };

        _assignmentRepositoryMock
            .Setup(repository => repository.GetTeacherAssignmentsByClassAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherAssignmentListQueryResult(
                [assignment],
                TotalStudentCount: 20,
                new Dictionary<Guid, TeacherAssignmentAttemptStats>(),
                new Dictionary<Guid, Guid> { [assignmentId] = importJobId }));

        var result = await _service.GetTeacherAssignmentsByClassAsync(_classId);

        result.Should().ContainSingle();
        result[0].ImportJobId.Should().Be(importJobId);
        result[0].Status.Should().Be(AssignmentStatuses.Draft);
    }

    [Fact]
    public async Task GetTeacherAssignmentsByClassAsync_EmptyClassId_ThrowsBadRequest()
    {
        var act = () => _service.GetTeacherAssignmentsByClassAsync(Guid.Empty);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task GetTeacherAssignmentsByClassAsync_OtherTeacherClass_ThrowsForbidden()
    {
        _classRepositoryMock
            .Setup(repository => repository.GetByIdAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = _classId,
                TeacherId = Guid.NewGuid()
            });

        var act = () => _service.GetTeacherAssignmentsByClassAsync(_classId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetTeacherAssignmentsByClassAsync_ClassNotFound_ThrowsNotFound()
    {
        _classRepositoryMock
            .Setup(repository => repository.GetByIdAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassEntity?)null);

        var act = () => _service.GetTeacherAssignmentsByClassAsync(_classId);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
