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
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class TeacherGradingTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Guid _classId = Guid.NewGuid();
    private readonly Guid _assignmentId = Guid.NewGuid();
    private readonly Guid _attemptId = Guid.NewGuid();
    private readonly Guid _studentId = Guid.NewGuid();
    private readonly Guid _mcqId = Guid.NewGuid();
    private readonly Guid _essayId = Guid.NewGuid();
    private readonly Guid _correctOptionId = Guid.NewGuid();
    private readonly Mock<IAssignmentRepository> _assignments = new();
    private readonly Mock<IObjectStorageService> _storage = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly AssignmentService _service;

    public TeacherGradingTests()
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(_userId);
        var users = new Mock<IUserRepository>();
        users
            .Setup(repository => repository.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = _teacherId, UserId = _userId });
        _unitOfWork.Setup(work => work.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _storage
            .Setup(storage => storage.ExistsAsync("test-bucket", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _storage
            .Setup(storage => storage.GetPresignedUrlAsync(
                "test-bucket",
                It.IsAny<string>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string key, TimeSpan _, CancellationToken _) =>
                key.Contains("preview", StringComparison.OrdinalIgnoreCase)
                    ? "https://signed/preview.pdf"
                    : $"https://signed/{key}");
        _service = AssignmentServiceFactory.Create(
            currentUser.Object,
            users.Object,
            _assignments.Object,
            objectStorageService: _storage.Object,
            unitOfWork: _unitOfWork.Object,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));
    }

    [Fact]
    public async Task GetTeacherGrading_ReturnsStudentAnswersAndCorrectOptions()
    {
        _assignments
            .Setup(repository => repository.GetAssignmentForTeacherGradingAsync(_assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateAssignment());

        var result = await _service.GetTeacherGradingAsync(_assignmentId);

        result.Questions.Should().ContainSingle(question => question.QuestionType == "MCQ" && question.CorrectOptionLabel == "A");
        result.Questions.Should().ContainSingle(question => question.QuestionType == "ESSAY");
        result.Questions.SelectMany(question => question.Options).Should().Contain(option => option.IsCorrect);
        var student = result.Students.Should().ContainSingle().Subject;
        student.Name.Should().Be("Nguyễn Minh Anh");
        student.ViolationCount.Should().Be(2);
        student.Answers.Should().Contain(answer => answer.QuestionId == _mcqId && answer.SelectedOptionLabel == "A" && answer.Score == 1);
        student.Answers.Should().Contain(answer =>
            answer.QuestionId == _essayId &&
            answer.AnswerText == "Lời giải" &&
            answer.Attachments.Single().Kind == "pdf" &&
            answer.Attachments.Single().PreviewUrl == "https://signed/preview.pdf");
    }

    [Fact]
    public async Task GetTeacherGrading_WrongTeacher_ThrowsForbidden()
    {
        var assignment = CreateAssignment();
        assignment.Class!.TeacherId = Guid.NewGuid();
        _assignments
            .Setup(repository => repository.GetAssignmentForTeacherGradingAsync(_assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        var act = () => _service.GetTeacherGradingAsync(_assignmentId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task SaveTeacherAttemptGrades_WhenEssayScored_MarksGradedWithoutChangingMcq()
    {
        var assignment = CreateAssignment();
        var attempt = assignment.Attempts.Single();
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var result = await _service.SaveTeacherAttemptGradesAsync(
            _assignmentId,
            _attemptId,
            new SaveTeacherAttemptGradesInput(
                "Làm tốt",
                [new SaveTeacherQuestionGradeInput(_essayId, 4, "Rõ ý"), new SaveTeacherQuestionGradeInput(_mcqId, 99, "bỏ qua")],
                ExpectedVersion: attempt.ConcurrencyToken));

        result.Status.Should().Be(AttemptStatuses.Graded);
        result.Score.Should().Be(5);
        result.PendingEssayCount.Should().Be(0);
        attempt.TeacherFeedback.Should().Be("Làm tốt");
        attempt.StudentAnswers.Single(answer => answer.QuestionId == _mcqId).Score.Should().Be(1);
        attempt.StudentAnswers.Single(answer => answer.QuestionId == _essayId).Score.Should().Be(4);
        attempt.StudentAnswers.Single(answer => answer.QuestionId == _essayId).Feedback.Should().Be("Rõ ý");
    }

    [Fact]
    public async Task SaveTeacherAttemptGrades_WhenEssayCleared_ReopensSubmittedWithoutChangingSubmittedAt()
    {
        var assignment = CreateAssignment();
        var attempt = assignment.Attempts.Single();
        var submittedAt = DateTime.UtcNow.AddHours(-1);
        attempt.Status = AttemptStatuses.Graded;
        attempt.Score = 5;
        attempt.SubmittedAt = submittedAt;
        attempt.StudentAnswers.Single(answer => answer.QuestionId == _essayId).Score = 4;
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var result = await _service.SaveTeacherAttemptGradesAsync(
            _assignmentId,
            _attemptId,
            new SaveTeacherAttemptGradesInput(
                "Làm tốt",
                [new SaveTeacherQuestionGradeInput(_essayId, null, "chưa chấm")],
                ExpectedVersion: attempt.ConcurrencyToken));

        result.Status.Should().Be(AttemptStatuses.Submitted);
        result.Score.Should().BeNull();
        result.PendingEssayCount.Should().Be(1);
        result.Subtotal.Should().Be(1);
        attempt.SubmittedAt.Should().Be(submittedAt);
        attempt.StudentAnswers.Single(answer => answer.QuestionId == _essayId).Score.Should().BeNull();
        attempt.StudentAnswers.Single(answer => answer.QuestionId == _mcqId).Score.Should().Be(1);
    }

    [Fact]
    public async Task SaveTeacherAttemptGrades_WhenEssayZero_MarksGraded()
    {
        var assignment = CreateAssignment();
        var attempt = assignment.Attempts.Single();
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var result = await _service.SaveTeacherAttemptGradesAsync(
            _assignmentId,
            _attemptId,
            new SaveTeacherAttemptGradesInput(
                null,
                [new SaveTeacherQuestionGradeInput(_essayId, 0, null)],
                ExpectedVersion: attempt.ConcurrencyToken));

        result.Status.Should().Be(AttemptStatuses.Graded);
        result.Score.Should().Be(1);
        result.PendingEssayCount.Should().Be(0);
    }

    [Fact]
    public async Task SaveTeacherAttemptGrades_StaleExpectedVersion_ThrowsConflict()
    {
        var assignment = CreateAssignment();
        var attempt = assignment.Attempts.Single();
        attempt.ConcurrencyToken = Guid.NewGuid();
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var act = () => _service.SaveTeacherAttemptGradesAsync(
            _assignmentId,
            _attemptId,
            new SaveTeacherAttemptGradesInput(
                "Làm tốt",
                [new SaveTeacherQuestionGradeInput(_essayId, 4, "Rõ ý")],
                ExpectedVersion: Guid.NewGuid()));

        await act.Should().ThrowAsync<ConflictException>().Where(exception => exception.Code == "GRADE_CONFLICT");
    }

    [Fact]
    public async Task SaveTeacherAttemptGrades_UnknownQuestion_ThrowsBadRequest()
    {
        var assignment = CreateAssignment();
        var attempt = assignment.Attempts.Single();
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var act = () => _service.SaveTeacherAttemptGradesAsync(
            _assignmentId,
            _attemptId,
            new SaveTeacherAttemptGradesInput(
                null,
                [new SaveTeacherQuestionGradeInput(Guid.NewGuid(), 1, null)],
                ExpectedVersion: attempt.ConcurrencyToken));

        await act.Should().ThrowAsync<BadRequestException>().Where(exception => exception.Code == "INVALID_QUESTION");
    }

    private async Task<(AssignmentAttempt Attempt, Func<SaveTeacherQuestionGradeInput, Task> Save)> GradingTargetAsync()
    {
        var assignment = CreateAssignment();
        var attempt = assignment.Attempts.Single();
        _assignments
            .Setup(repository => repository.GetAttemptByIdAsync(_attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        await Task.CompletedTask;
        return (attempt, grade => _service.SaveTeacherAttemptGradesAsync(_assignmentId, _attemptId,
            new SaveTeacherAttemptGradesInput(null, [grade], ExpectedVersion: attempt.ConcurrencyToken)));
    }

    [Fact]
    public async Task SaveTeacherAttemptGrades_WithoutVersion_IsRejected()
    {
        var (attempt, _) = await GradingTargetAsync();
        var act = () => _service.SaveTeacherAttemptGradesAsync(_assignmentId, _attemptId,
            new SaveTeacherAttemptGradesInput(null, [new SaveTeacherQuestionGradeInput(_essayId, 4, null)]));
        (await act.Should().ThrowAsync<BadRequestException>()).Which.Code.Should().Be("GRADE_VERSION_REQUIRED");
        attempt.StudentAnswers.Single(a => a.QuestionId == _essayId).Score.Should().NotBe(4);
    }

    [Theory]
    [InlineData("AI_SUGGESTED", null, 2.0, "INVALID_GRADING_STATUS")]
    [InlineData(null, "ROBOT", 2.0, "INVALID_GRADED_BY")]
    [InlineData(null, null, 9.0, "INVALID_AI_SUGGESTED_SCORE")]
    public async Task SaveTeacherAttemptGrades_RejectsForgedAiFields(string? status, string? gradedBy, double aiScore, string code)
    {
        var (_, save) = await GradingTargetAsync();
        var act = () => save(new SaveTeacherQuestionGradeInput(_essayId, 2, null, (decimal)aiScore, null, status, gradedBy));
        (await act.Should().ThrowAsync<BadRequestException>()).Which.Code.Should().Be(code);
    }

    [Fact]
    public async Task SaveTeacherAttemptGrades_ConfirmWithoutScore_IsRejected()
    {
        var (_, save) = await GradingTargetAsync();
        var act = () => save(new SaveTeacherQuestionGradeInput(_essayId, null, null, GradingStatus: GradingStatuses.TeacherConfirmed));
        (await act.Should().ThrowAsync<BadRequestException>()).Which.Code.Should().Be("INVALID_GRADING_STATUS");
    }

    [Fact]
    public async Task SaveTeacherAttemptGrades_AfterPublish_AllowsManualScoreButNotNewAiResult()
    {
        var (attempt, save) = await GradingTargetAsync();
        attempt.GradesPublishedAt = DateTime.UtcNow;

        var forged = () => save(new SaveTeacherQuestionGradeInput(_essayId, 3, null, AiFeedbackJson: "{\"new\":true}"));
        (await forged.Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be("GRADES_PUBLISHED");

        await save(new SaveTeacherQuestionGradeInput(_essayId, 3, "Sửa tay", GradingStatus: GradingStatuses.TeacherConfirmed,
            GradedBy: GradedByTypes.TeacherManual));
        attempt.StudentAnswers.Single(a => a.QuestionId == _essayId).Score.Should().Be(3);
    }

    private Assignment CreateAssignment()
    {
        var mcq = new AssignmentQuestion
        {
            QuestionId = _mcqId,
            AssignmentId = _assignmentId,
            QuestionType = "MCQ",
            Content = "1+1?",
            Score = 1,
            OrderIndex = 1,
            Options =
            [
                new AssignmentQuestionOption { OptionId = _correctOptionId, Content = "2", IsCorrect = true, OrderIndex = 1 },
                new AssignmentQuestionOption { OptionId = Guid.NewGuid(), Content = "3", IsCorrect = false, OrderIndex = 2 }
            ]
        };
        var essay = new AssignmentQuestion
        {
            QuestionId = _essayId,
            AssignmentId = _assignmentId,
            QuestionType = "ESSAY",
            Content = "Giải thích",
            Score = 4,
            OrderIndex = 2,
            Options = []
        };
        var assignment = new Assignment
        {
            AssignmentId = _assignmentId,
            ClassId = _classId,
            Title = "Kiểm tra",
            Status = AssignmentStatuses.Published,
            TotalScore = 5,
            Class = new ClassEntity { ClassId = _classId, TeacherId = _teacherId, ClassName = "Toán 9A" },
            Questions = [mcq, essay]
        };
        var attempt = new AssignmentAttempt
        {
            AttemptId = _attemptId,
            AssignmentId = _assignmentId,
            StudentId = _studentId,
            Status = AttemptStatuses.Submitted,
            ViolationCount = 2,
            SubmittedAt = DateTime.UtcNow,
            Assignment = assignment,
            Student = new StudentProfile
            {
                StudentId = _studentId,
                User = new User { FullName = "Nguyễn Minh Anh" }
            },
            StudentAnswers =
            [
                new StudentAnswer
                {
                    AttemptId = _attemptId,
                    QuestionId = _mcqId,
                    SelectedOptionId = _correctOptionId,
                    Score = 1
                },
                new StudentAnswer
                {
                    AttemptId = _attemptId,
                    QuestionId = _essayId,
                    AnswerText = "Lời giải",
                    Attachments =
                    [
                        new StudentAnswerAttachment
                        {
                            FileName = "a.docx",
                            OriginalName = "bai.docx",
                            ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                            ObjectKey = "attempts/a/answers/q/a.docx",
                            PreviewKey = "attempts/a/answers/q/a.preview.pdf",
                            SizeBytes = 12
                        }
                    ]
                }
            ]
        };
        assignment.Attempts = [attempt];
        return assignment;
    }
}
