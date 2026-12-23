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
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class StudentExamServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _studentId = Guid.NewGuid();
    private readonly StudentProfile _studentProfile;

    private readonly Mock<ICurrentUser> _currentUserMock;
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IAssignmentRepository> _assignmentRepositoryMock = new();
    private readonly Mock<IGradingService> _gradingServiceMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private readonly AssignmentService _service;

    public StudentExamServiceTests()
    {
        _currentUserMock = MockCurrentUser.CreateAuthenticated(_userId);
        _studentProfile = new StudentProfile
        {
            StudentId = _studentId,
            UserId = _userId
        };

        _userRepositoryMock
            .Setup(u => u.GetStudentProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_studentProfile);

        _gradingServiceMock
            .Setup(service => service.SummarizeAttempt(It.IsAny<AssignmentAttempt>()))
            .Returns(new GradingResult(0, 0, 0, 0, 0, 0, FinalScore: 0));

        _service = AssignmentServiceFactory.Create(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            _assignmentRepositoryMock.Object,
            gradingService: _gradingServiceMock.Object,
            unitOfWork: _unitOfWorkMock.Object);
    }

    [Fact]
    public async Task GetPublishedExams_EnrolledStudent_ReturnsExamSummaries()
    {
        // Arrange
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            Title = "Kiểm tra Học kỳ",
            Description = "Mô tả",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            Class = new ClassEntity
            {
                ClassName = "Lớp 10A",
                Subject = new Subject { SubjectName = "Toán" }
            },
            Questions = [new AssignmentQuestion()],
            DurationMinutes = 45,
            TotalScore = 10.0m,
            CreatedAt = DateTime.UtcNow,
            Deadline = DateTime.UtcNow.AddDays(1),
            Attempts = []
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetPublishedExamsForStudentAsync(_studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);

        // Act
        var result = await _service.GetPublishedExamsAsync();

        // Assert
        result.Should().HaveCount(1);
        result[0].ExamId.Should().Be(examId);
        result[0].ClassId.Should().Be(classId);
        result[0].Name.Should().Be("Kiểm tra Học kỳ");
        result[0].ClassName.Should().Be("Lớp 10A");
        result[0].SubjectName.Should().Be("Toán");
        result[0].QuestionCount.Should().Be(1);
        result[0].AttemptStatus.Should().Be("NotStarted");
    }

    [Fact]
    public async Task GetExamDetail_EnrolledStudent_ReturnsExamDetail()
    {
        // Arrange
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            Title = "Kiểm tra 1 tiết",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            Class = new ClassEntity
            {
                ClassId = classId,
                ClassName = "Lớp 10A",
                Subject = new Subject { SubjectName = "Toán" }
            },
            Questions = [new AssignmentQuestion()],
            DurationMinutes = 45,
            TotalScore = 10.0m
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAssignmentByIdAsync(examId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        _assignmentRepositoryMock
            .Setup(a => a.IsStudentEnrolledInClassAsync(classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptsByAssignmentAndStudentAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        // Act
        var result = await _service.GetExamDetailAsync(examId);

        // Assert
        result.Should().NotBeNull();
        result.ExamId.Should().Be(examId);
        result.ClassId.Should().Be(classId);
        result.Name.Should().Be("Kiểm tra 1 tiết");
        result.AttemptStatus.Should().Be("NotStarted");
    }

    [Fact]
    public async Task GetPublishedExams_WithClassFilter_ReturnsExamsFromRequestedClass()
    {
        var classId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = classId,
            Title = "Filtered exam",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            Questions = [],
            Attempts = []
        };

        _assignmentRepositoryMock
            .Setup(repository => repository.IsStudentEnrolledInClassAsync(
                classId,
                _studentId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _assignmentRepositoryMock
            .Setup(repository => repository.GetPublishedExamsForStudentAsync(
                _studentId,
                classId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);

        var result = await _service.GetPublishedExamsAsync(classId);

        result.Should().ContainSingle();
        result[0].ClassId.Should().Be(classId);
    }

    [Fact]
    public async Task GetPublishedExams_WithUnenrolledClassFilter_ThrowsForbidden()
    {
        var classId = Guid.NewGuid();
        _assignmentRepositoryMock
            .Setup(repository => repository.IsStudentEnrolledInClassAsync(
                classId,
                _studentId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var act = () => _service.GetPublishedExamsAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>();
        _assignmentRepositoryMock.Verify(
            repository => repository.GetPublishedExamsForStudentAsync(
                It.IsAny<Guid>(),
                classId,
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetExamDetail_UnenrolledStudent_ThrowsForbiddenException()
    {
        // Arrange
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            IsExam = true,
            Status = AssignmentStatuses.Published,
            Class = new ClassEntity { ClassId = classId }
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAssignmentByIdAsync(examId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        _assignmentRepositoryMock
            .Setup(a => a.IsStudentEnrolledInClassAsync(classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        var act = () => _service.GetExamDetailAsync(examId);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UnpublishedExam_IsHiddenFromDetailAndCannotBeStarted()
    {
        var examId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = examId,
            IsExam = true,
            Status = AssignmentStatuses.Draft
        };
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAssignmentByIdAsync(examId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAssignmentByIdAsync(examId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        var detailAct = () => _service.GetExamDetailAsync(examId);
        var startAct = () => _service.StartAttemptAsync(examId);

        await detailAct.Should().ThrowAsync<NotFoundException>();
        await startAct.Should().ThrowAsync<NotFoundException>();
        _assignmentRepositoryMock.Verify(
            repository => repository.IsStudentEnrolledInClassAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task StartAttempt_ValidExam_CreatesNewAttemptWithCorrectExpiry()
    {
        // Arrange
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            Title = "Kiểm tra 45 phút",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            DurationMinutes = 45,
            Deadline = DateTime.UtcNow.AddHours(2)
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAssignmentByIdAsync(examId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        _assignmentRepositoryMock
            .Setup(a => a.IsStudentEnrolledInClassAsync(classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _assignmentRepositoryMock
            .Setup(a => a.GetActiveAttemptAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentAttempt?)null);

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptsByAssignmentAndStudentAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        AssignmentAttempt? capturedAttempt = null;
        _assignmentRepositoryMock
            .Setup(a => a.AddAttemptAsync(It.IsAny<AssignmentAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<AssignmentAttempt, CancellationToken>((at, _) => capturedAttempt = at);

        // Act
        var result = await _service.StartAttemptAsync(examId);

        // Assert
        result.Should().NotBeNull();
        result.ExamId.Should().Be(examId);
        result.Status.Should().Be(AttemptStatuses.InProgress);
        result.DurationMinutes.Should().Be(45);
        result.ExpiresAt.Should().BeCloseTo(result.StartedAt.AddMinutes(45), TimeSpan.FromSeconds(2));

        capturedAttempt.Should().NotBeNull();
        capturedAttempt!.StudentId.Should().Be(_studentId);
        capturedAttempt.Status.Should().Be(AttemptStatuses.InProgress);

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task StartAttempt_ExistingActiveAttempt_ResumesWithoutCreatingDuplicate()
    {
        // Arrange
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var existingAttemptId = Guid.NewGuid();
        var startedAt = DateTime.UtcNow.AddMinutes(-10);

        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            Title = "Kiểm tra 45 phút",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            DurationMinutes = 45,
            Deadline = DateTime.UtcNow.AddHours(2)
        };

        var activeAttempt = new AssignmentAttempt
        {
            AttemptId = existingAttemptId,
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = startedAt,
            Status = AttemptStatuses.InProgress
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAssignmentByIdAsync(examId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        _assignmentRepositoryMock
            .Setup(a => a.IsStudentEnrolledInClassAsync(classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _assignmentRepositoryMock
            .Setup(a => a.GetActiveAttemptAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeAttempt);

        // Act
        var result = await _service.StartAttemptAsync(examId);

        // Assert
        result.AttemptId.Should().Be(existingAttemptId);
        result.StartedAt.Should().Be(startedAt);

        _assignmentRepositoryMock.Verify(a => a.AddAttemptAsync(It.IsAny<AssignmentAttempt>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(120, 120, 10)]
    [InlineData(3, 120, 3)]
    [InlineData(120, 2, 2)]
    public async Task StartAttempt_ResumeBoundsSavedExpiry(int deadlineMinutes, int savedMinutes, int expectedMinutes)
    {
        var started = DateTime.UtcNow.AddSeconds(-10);
        var assignment = new Assignment
        {
            AssignmentId = Guid.NewGuid(), ClassId = Guid.NewGuid(), Title = "Timed exam",
            IsExam = true, Status = AssignmentStatuses.Published, DurationMinutes = 10,
            Deadline = started.AddMinutes(deadlineMinutes)
        };
        var attempt = new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(), AssignmentId = assignment.AssignmentId, StudentId = _studentId,
            StartedAt = started, ExpiresAt = started.AddMinutes(savedMinutes), Status = AttemptStatuses.InProgress
        };
        _assignmentRepositoryMock.Setup(x => x.GetAssignmentByIdAsync(assignment.AssignmentId, false, true, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);
        _assignmentRepositoryMock.Setup(x => x.IsStudentEnrolledInClassAsync(assignment.ClassId, _studentId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _assignmentRepositoryMock.Setup(x => x.GetActiveAttemptAsync(assignment.AssignmentId, _studentId, It.IsAny<CancellationToken>())).ReturnsAsync(attempt);

        var result = await _service.StartAttemptAsync(assignment.AssignmentId);

        result.ExpiresAt.Should().Be(started.AddMinutes(expectedMinutes));
        result.StartedAt.Should().Be(started);
        _assignmentRepositoryMock.Verify(x => x.AddAttemptAsync(It.IsAny<AssignmentAttempt>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StartAttempt_AlreadySubmitted_ThrowsConflictException()
    {
        // Arrange
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            IsExam = true,
            Status = AssignmentStatuses.Published,
            DurationMinutes = 45
        };

        var completedAttempt = new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            AssignmentId = examId,
            StudentId = _studentId,
            Status = AttemptStatuses.Graded
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAssignmentByIdAsync(examId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        _assignmentRepositoryMock
            .Setup(a => a.IsStudentEnrolledInClassAsync(classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        _assignmentRepositoryMock
            .Setup(a => a.GetActiveAttemptAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentAttempt?)null);

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptsByAssignmentAndStudentAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([completedAttempt]);

        // Act
        var act = () => _service.StartAttemptAsync(examId);

        // Assert
        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("ATTEMPT_ALREADY_COMPLETED");
    }

    [Fact]
    public async Task SaveAnswer_FirstTime_AddsNewStudentAnswer()
    {
        // Arrange
        var attemptId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var choiceId = Guid.NewGuid();

        var question = new AssignmentQuestion
        {
            QuestionId = questionId,
            Options = [new AssignmentQuestionOption { OptionId = choiceId, QuestionId = questionId }]
        };

        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                DurationMinutes = 45,
                Questions = [question]
            }
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        _assignmentRepositoryMock
            .Setup(a => a.GetStudentAnswerAsync(attemptId, questionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StudentAnswer?)null);

        StudentAnswer? capturedAnswer = null;
        _assignmentRepositoryMock
            .Setup(a => a.AddStudentAnswerAsync(It.IsAny<StudentAnswer>(), It.IsAny<CancellationToken>()))
            .Callback<StudentAnswer, CancellationToken>((sa, _) => capturedAnswer = sa);

        var input = new SaveStudentAnswerInput(choiceId, null);

        // Act
        await _service.SaveAnswerAsync(attemptId, questionId, input);

        // Assert
        capturedAnswer.Should().NotBeNull();
        capturedAnswer!.AttemptId.Should().Be(attemptId);
        capturedAnswer.QuestionId.Should().Be(questionId);
        capturedAnswer.SelectedOptionId.Should().Be(choiceId);

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveAnswer_ExistingAnswer_UpdatesSelectedOption()
    {
        // Arrange
        var attemptId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var oldChoiceId = Guid.NewGuid();
        var newChoiceId = Guid.NewGuid();

        var question = new AssignmentQuestion
        {
            QuestionId = questionId,
            Options =
            [
                new AssignmentQuestionOption { OptionId = oldChoiceId, QuestionId = questionId },
                new AssignmentQuestionOption { OptionId = newChoiceId, QuestionId = questionId }
            ]
        };

        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                DurationMinutes = 45,
                Questions = [question]
            }
        };

        var existingAnswer = new StudentAnswer
        {
            AnswerId = Guid.NewGuid(),
            AttemptId = attemptId,
            QuestionId = questionId,
            SelectedOptionId = oldChoiceId
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        _assignmentRepositoryMock
            .Setup(a => a.GetStudentAnswerAsync(attemptId, questionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingAnswer);

        var input = new SaveStudentAnswerInput(newChoiceId, null);

        // Act
        await _service.SaveAnswerAsync(attemptId, questionId, input);

        // Assert
        existingAnswer.SelectedOptionId.Should().Be(newChoiceId);
        _assignmentRepositoryMock.Verify(a => a.UpdateStudentAnswer(existingAnswer), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveAnswer_ExpiredAttempt_ThrowsBadRequest()
    {
        // Arrange
        var attemptId = Guid.NewGuid();
        var questionId = Guid.NewGuid();

        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-60), // started 60 mins ago
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                DurationMinutes = 45, // only 45 min duration -> expired!
                Questions = []
            }
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        _gradingServiceMock
            .Setup(g => g.GradeAttempt(attempt))
            .Returns(new GradingResult(0, 10, 0, 0, 0, 0));

        var input = new SaveStudentAnswerInput(Guid.NewGuid(), null);

        // Act
        var act = () => _service.SaveAnswerAsync(attemptId, questionId, input);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("ATTEMPT_EXPIRED");
    }

    [Fact]
    public async Task SubmitAttempt_ValidAttempt_GradesAndReturnsResult()
    {
        // Arrange
        var attemptId = Guid.NewGuid();
        var examId = Guid.NewGuid();

        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-20),
            ExpiresAt = DateTime.UtcNow.AddMinutes(25),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                AssignmentId = examId,
                Title = "Bài kiểm tra Toán",
                TotalScore = 10.0m,
                DurationMinutes = 45,
                Deadline = DateTime.UtcNow.AddHours(2),
                Questions = []
            },
            StudentAnswers = []
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        _gradingServiceMock
            .Setup(g => g.SummarizeAttempt(attempt))
            .Returns(new GradingResult(
                Score: 8.5m,
                TotalScore: 10.0m,
                CorrectCount: 8,
                WrongCount: 1,
                UnansweredCount: 1,
                TotalQuestions: 10,
                FinalScore: 8.5m));

        // Act
        var result = await _service.SubmitAttemptAsync(attemptId);

        // Assert
        result.Should().NotBeNull();
        result.AttemptId.Should().Be(attemptId);
        result.Score.Should().BeNull();
        attempt.Score.Should().Be(8.5m);
        result.CorrectCount.Should().BeNull();
        result.Status.Should().Be(AttemptStatuses.Graded);

        attempt.Status.Should().Be(AttemptStatuses.Graded);
        attempt.Score.Should().Be(8.5m);
        attempt.SubmittedAt.Should().NotBeNull();

        _assignmentRepositoryMock.Verify(a => a.UpdateAttempt(attempt), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SubmitAttempt_DoubleSubmit_ReturnsExistingResultIdempotently()
    {
        // Arrange
        var attemptId = Guid.NewGuid();
        var examId = Guid.NewGuid();

        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-30),
            SubmittedAt = DateTime.UtcNow.AddMinutes(-5),
            Status = AttemptStatuses.Graded,
            Score = 9.0m,
            Assignment = new Assignment
            {
                AssignmentId = examId,
                Title = "Bài kiểm tra Toán",
                TotalScore = 10.0m,
                Questions = []
            },
            StudentAnswers = []
        };

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        // Act
        var result = await _service.SubmitAttemptAsync(attemptId);

        // Assert
        result.Should().NotBeNull();
        result.Score.Should().BeNull();
        attempt.Score.Should().Be(9.0m);
        result.Status.Should().Be(AttemptStatuses.Graded);

        _gradingServiceMock.Verify(g => g.GradeAttempt(It.IsAny<AssignmentAttempt>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPublishedExams_DefensivelyFiltersUnpublishedAssignments()
    {
        _assignmentRepositoryMock
            .Setup(repository => repository.GetPublishedExamsForStudentAsync(
                _studentId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new Assignment
                {
                    AssignmentId = Guid.NewGuid(),
                    IsExam = true,
                    Status = AssignmentStatuses.Published
                },
                new Assignment
                {
                    AssignmentId = Guid.NewGuid(),
                    IsExam = true,
                    Status = AssignmentStatuses.Draft
                }
            ]);

        var result = await _service.GetPublishedExamsAsync();

        result.Should().ContainSingle();
    }

    [Fact]
    public async Task StartAttempt_DeadlineBeforeDuration_PersistsDeadlineAsExpiry()
    {
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var deadline = DateTime.UtcNow.AddMinutes(5);
        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            Title = "Closing soon",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            DurationMinutes = 45,
            Deadline = deadline
        };
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAssignmentByIdAsync(examId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock
            .Setup(repository => repository.IsStudentEnrolledInClassAsync(classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAttemptsByAssignmentAndStudentAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        AssignmentAttempt? savedAttempt = null;
        _assignmentRepositoryMock
            .Setup(repository => repository.AddAttemptAsync(It.IsAny<AssignmentAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<AssignmentAttempt, CancellationToken>((attempt, _) => savedAttempt = attempt);

        var result = await _service.StartAttemptAsync(examId);

        result.ExpiresAt.Should().Be(deadline);
        savedAttempt!.ExpiresAt.Should().Be(deadline);
    }

    [Fact]
    public async Task StartAttempt_NullDuration_ExpiresAtDeadlineOnly()
    {
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var deadline = DateTime.UtcNow.AddHours(2);
        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            Title = "Unlimited duration",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            DurationMinutes = null,
            Deadline = deadline
        };
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAssignmentByIdAsync(examId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock
            .Setup(repository => repository.IsStudentEnrolledInClassAsync(classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAttemptsByAssignmentAndStudentAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        AssignmentAttempt? savedAttempt = null;
        _assignmentRepositoryMock
            .Setup(repository => repository.AddAttemptAsync(It.IsAny<AssignmentAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<AssignmentAttempt, CancellationToken>((attempt, _) => savedAttempt = attempt);

        var result = await _service.StartAttemptAsync(examId);

        result.DurationMinutes.Should().BeNull();
        result.ExpiresAt.Should().Be(deadline);
        savedAttempt!.ExpiresAt.Should().Be(deadline);
        // Must not expire after a hard-coded 45 minutes.
        savedAttempt.ExpiresAt.Should().NotBeCloseTo(DateTime.UtcNow.AddMinutes(45), TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task StartAttempt_ConcurrentInsert_ReusesCommittedActiveAttempt()
    {
        var examId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = examId,
            ClassId = classId,
            Title = "Concurrent start",
            IsExam = true,
            Status = AssignmentStatuses.Published,
            DurationMinutes = 30
        };
        var committedAttempt = new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddMinutes(30),
            Status = AttemptStatuses.InProgress
        };
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAssignmentByIdAsync(examId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock
            .Setup(repository => repository.IsStudentEnrolledInClassAsync(classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _assignmentRepositoryMock
            .SetupSequence(repository => repository.GetActiveAttemptAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentAttempt?)null)
            .ReturnsAsync(committedAttempt);
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAttemptsByAssignmentAndStudentAsync(examId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConflictException("duplicate", "ATTEMPT_ALREADY_EXISTS"));

        var result = await _service.StartAttemptAsync(examId);

        result.AttemptId.Should().Be(committedAttempt.AttemptId);
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.ClearTrackedChanges(), Times.Once);
    }

    [Fact]
    public async Task SaveAnswer_ConcurrentInsert_RetriesAsUpdateWithoutDuplicate()
    {
        var attemptId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var choiceId = Guid.NewGuid();
        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-1),
            ExpiresAt = DateTime.UtcNow.AddMinutes(29),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                DurationMinutes = 30,
                Questions = [
                    new AssignmentQuestion
                    {
                        QuestionId = questionId,
                        Options = [new AssignmentQuestionOption { OptionId = choiceId }]
                    }
                ]
            }
        };
        var concurrentAnswer = new StudentAnswer
        {
            AttemptId = attemptId,
            QuestionId = questionId,
            SelectedOptionId = Guid.NewGuid()
        };
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        _assignmentRepositoryMock
            .SetupSequence(repository => repository.GetStudentAnswerAsync(attemptId, questionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StudentAnswer?)null)
            .ReturnsAsync(concurrentAnswer);
        _unitOfWorkMock
            .SetupSequence(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConflictException("duplicate", "ANSWER_WRITE_CONFLICT"))
            .ReturnsAsync(1);

        await _service.SaveAnswerAsync(attemptId, questionId, new SaveStudentAnswerInput(choiceId));

        concurrentAnswer.SelectedOptionId.Should().Be(choiceId);
        _assignmentRepositoryMock.Verify(
            repository => repository.AddStudentAnswerAsync(It.IsAny<StudentAnswer>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _assignmentRepositoryMock.Verify(repository => repository.UpdateStudentAnswer(concurrentAnswer), Times.Once);
    }

    [Fact]
    public async Task SubmitAttempt_AfterServerExpiry_GradesOnceAndKeepsExpiredTerminalState()
    {
        var attemptId = Guid.NewGuid();
        var expiresAt = DateTime.UtcNow.AddMinutes(-1);
        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            AssignmentId = Guid.NewGuid(),
            StudentId = _studentId,
            StartedAt = expiresAt.AddMinutes(-30),
            ExpiresAt = expiresAt,
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment { Title = "Expired", TotalScore = 10, Questions = [] },
            StudentAnswers = []
        };
        _assignmentRepositoryMock
            .Setup(repository => repository.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        _gradingServiceMock
            .Setup(service => service.SummarizeAttempt(attempt))
            .Returns(new GradingResult(4, 10, 4, 6, 0, 10, FinalScore: 4));

        var result = await _service.SubmitAttemptAsync(attemptId);

        result.Status.Should().Be(AttemptStatuses.Expired);
        result.Score.Should().BeNull();
        attempt.Score.Should().Be(4);
        attempt.SubmittedAt.Should().Be(expiresAt);
        _gradingServiceMock.Verify(service => service.GradeMcqAnswers(attempt), Times.Once);
        _gradingServiceMock.Verify(service => service.SummarizeAttempt(attempt), Times.Once);
    }

    [Fact]
    public async Task SubmitAttempt_ConcurrentSubmit_ReturnsSingleStoredResult()
    {
        var attemptId = Guid.NewGuid();
        var examId = Guid.NewGuid();
        var inProgress = new AssignmentAttempt
        {
            AttemptId = attemptId,
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            ExpiresAt = DateTime.UtcNow.AddMinutes(25),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment { AssignmentId = examId, Title = "Exam", TotalScore = 10, Questions = [] },
            StudentAnswers = []
        };
        var committed = new AssignmentAttempt
        {
            AttemptId = attemptId,
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = inProgress.StartedAt,
            SubmittedAt = DateTime.UtcNow,
            Status = AttemptStatuses.Graded,
            Score = 8,
            Assignment = inProgress.Assignment,
            StudentAnswers = []
        };
        _assignmentRepositoryMock
            .SetupSequence(repository => repository.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inProgress)
            .ReturnsAsync(committed);
        _gradingServiceMock
            .Setup(service => service.SummarizeAttempt(inProgress))
            .Returns(new GradingResult(8, 10, 8, 2, 0, 10, FinalScore: 8));
        _unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TransactionConflictException("stale", new InvalidOperationException()));

        var result = await _service.SubmitAttemptAsync(attemptId);

        result.Score.Should().BeNull();
        committed.Score.Should().Be(8);
        result.Status.Should().Be(AttemptStatuses.Graded);
        _gradingServiceMock.Verify(service => service.GradeMcqAnswers(inProgress), Times.Once);
        _gradingServiceMock.Verify(service => service.SummarizeAttempt(inProgress), Times.Once);
        _unitOfWorkMock.Verify(unitOfWork => unitOfWork.ClearTrackedChanges(), Times.Once);
    }
}
