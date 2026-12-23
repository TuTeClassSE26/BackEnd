using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class StudentEssayFlowTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _studentId = Guid.NewGuid();
    private readonly Mock<IAssignmentRepository> _assignmentRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly AssignmentService _service;

    public StudentEssayFlowTests()
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(_userId);
        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(u => u.GetStudentProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentProfile { StudentId = _studentId, UserId = _userId });

        _service = AssignmentServiceFactory.Create(
            currentUser.Object,
            userRepository.Object,
            _assignmentRepositoryMock.Object,
            unitOfWork: _unitOfWorkMock.Object);
    }

    [Fact]
    public async Task SaveAnswer_EssayText_PersistsAndReloads()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateEssayAttempt(questionId);
        StudentAnswer? saved = null;

        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        _assignmentRepositoryMock
            .Setup(a => a.GetStudentAnswerAsync(attempt.AttemptId, questionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => saved);
        _assignmentRepositoryMock
            .Setup(a => a.AddStudentAnswerAsync(It.IsAny<StudentAnswer>(), It.IsAny<CancellationToken>()))
            .Callback<StudentAnswer, CancellationToken>((answer, _) =>
            {
                saved = answer;
                attempt.StudentAnswers.Add(answer);
            });

        await _service.SaveAnswerAsync(
            attempt.AttemptId,
            questionId,
            new SaveStudentAnswerInput(null, "  Lời giải của học sinh  "));

        saved.Should().NotBeNull();
        saved!.AnswerText.Should().Be("Lời giải của học sinh");
        saved.SelectedOptionId.Should().BeNull();

        var reload = await _service.GetAttemptQuestionsAsync(attempt.AttemptId);
        reload.Questions.Should().ContainSingle(q => q.QuestionType == "ESSAY" && q.Choices.Count == 0);
        reload.SavedAnswers.Should().ContainSingle(a => a.AnswerText == "Lời giải của học sinh");
    }

    [Fact]
    public async Task SaveAnswer_EssayWithSelectedOption_Throws()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateEssayAttempt(questionId);
        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var act = () => _service.SaveAnswerAsync(
            attempt.AttemptId,
            questionId,
            new SaveStudentAnswerInput(Guid.NewGuid(), "text"));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("ESSAY_OPTION_NOT_ALLOWED");
    }

    [Fact]
    public async Task SaveAnswer_McqWithAnswerText_Throws()
    {
        var questionId = Guid.NewGuid();
        var optionId = Guid.NewGuid();
        var attempt = CreateMcqAttempt(questionId, optionId);
        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var act = () => _service.SaveAnswerAsync(
            attempt.AttemptId,
            questionId,
            new SaveStudentAnswerInput(optionId, "không được"));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("MCQ_ANSWER_TEXT_NOT_ALLOWED");
    }

    [Fact]
    public async Task SubmitAttempt_ExamWithEssay_BecomesSubmittedWithoutScore()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateEssayAttempt(questionId);
        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var result = await _service.SubmitAttemptAsync(attempt.AttemptId);

        result.Status.Should().Be(AttemptStatuses.Submitted);
        result.Score.Should().BeNull();
        result.TotalScore.Should().BeNull();
        result.CorrectCount.Should().BeNull();
        attempt.Status.Should().Be(AttemptStatuses.Submitted);
        attempt.Score.Should().BeNull();
    }

    [Fact]
    public async Task TimedOutEssayAttempt_BecomesSubmittedNotExpired()
    {
        var questionId = Guid.NewGuid();
        var attempt = CreateEssayAttempt(questionId);
        attempt.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        attempt.Assignment.Deadline = DateTime.UtcNow.AddMinutes(-1);
        attempt.Assignment.DurationMinutes = 45;
        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var result = await _service.SubmitAttemptAsync(attempt.AttemptId);

        result.Status.Should().Be(AttemptStatuses.Submitted);
        attempt.Status.Should().Be(AttemptStatuses.Submitted);
        attempt.Score.Should().BeNull();
    }

    [Fact]
    public async Task SubmitAttempt_MixedExam_PersistsMcqScoreAndKeepsEssayPending()
    {
        var mcqId = Guid.NewGuid();
        var essayId = Guid.NewGuid();
        var correctOptionId = Guid.NewGuid();
        var attempt = CreateMixedAttempt(mcqId, essayId, correctOptionId, selectedOptionId: correctOptionId);
        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);
        _assignmentRepositoryMock
            .Setup(a => a.AddStudentAnswerAsync(It.IsAny<StudentAnswer>(), It.IsAny<CancellationToken>()))
            .Callback<StudentAnswer, CancellationToken>((answer, _) => attempt.StudentAnswers.Add(answer));

        var result = await _service.SubmitAttemptAsync(attempt.AttemptId);

        result.Status.Should().Be(AttemptStatuses.Submitted);
        result.Score.Should().BeNull();
        attempt.Status.Should().Be(AttemptStatuses.Submitted);
        attempt.Score.Should().BeNull();
        attempt.StudentAnswers.Single(answer => answer.QuestionId == mcqId).Score.Should().Be(4.0m);
        attempt.StudentAnswers.Single(answer => answer.QuestionId == essayId).Score.Should().BeNull();
    }

    [Fact]
    public async Task TimedOutMixedAttempt_PersistsMcqLikeManualSubmit()
    {
        var mcqId = Guid.NewGuid();
        var essayId = Guid.NewGuid();
        var correctOptionId = Guid.NewGuid();
        var attempt = CreateMixedAttempt(mcqId, essayId, correctOptionId, selectedOptionId: correctOptionId);
        attempt.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        attempt.Assignment.Deadline = DateTime.UtcNow.AddMinutes(-1);
        _assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var result = await _service.SubmitAttemptAsync(attempt.AttemptId);

        result.Status.Should().Be(AttemptStatuses.Submitted);
        attempt.Status.Should().Be(AttemptStatuses.Submitted);
        attempt.Score.Should().BeNull();
        attempt.StudentAnswers.Single(answer => answer.QuestionId == mcqId).Score.Should().Be(4.0m);
        attempt.StudentAnswers.Single(answer => answer.QuestionId == essayId).Score.Should().BeNull();
    }

    private AssignmentAttempt CreateMixedAttempt(
        Guid mcqId,
        Guid essayId,
        Guid correctOptionId,
        Guid selectedOptionId)
    {
        var examId = Guid.NewGuid();
        return new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            ExpiresAt = DateTime.UtcNow.AddMinutes(40),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                AssignmentId = examId,
                Title = "Đề hỗn hợp",
                TotalScore = 10.0m,
                DurationMinutes = 45,
                Deadline = DateTime.UtcNow.AddHours(2),
                Questions =
                [
                    new AssignmentQuestion
                    {
                        QuestionId = mcqId,
                        AssignmentId = examId,
                        QuestionType = "MCQ",
                        Content = "1+1=?",
                        Score = 4.0m,
                        OrderIndex = 1,
                        Options =
                        [
                            new AssignmentQuestionOption
                            {
                                OptionId = correctOptionId,
                                QuestionId = mcqId,
                                Content = "2",
                                IsCorrect = true,
                                OrderIndex = 1
                            }
                        ]
                    },
                    new AssignmentQuestion
                    {
                        QuestionId = essayId,
                        AssignmentId = examId,
                        QuestionType = "ESSAY",
                        Content = "Giải thích",
                        Score = 6.0m,
                        OrderIndex = 2,
                        Options = []
                    }
                ]
            },
            StudentAnswers =
            [
                new StudentAnswer
                {
                    AttemptId = Guid.Empty,
                    QuestionId = mcqId,
                    SelectedOptionId = selectedOptionId
                },
                new StudentAnswer
                {
                    AttemptId = Guid.Empty,
                    QuestionId = essayId,
                    AnswerText = "Bài làm"
                }
            ]
        };
    }

    private AssignmentAttempt CreateEssayAttempt(Guid questionId)
    {
        var examId = Guid.NewGuid();
        return new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            ExpiresAt = DateTime.UtcNow.AddMinutes(40),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                AssignmentId = examId,
                Title = "Đề tự luận",
                TotalScore = 10.0m,
                DurationMinutes = 45,
                Deadline = DateTime.UtcNow.AddHours(2),
                Questions =
                [
                    new AssignmentQuestion
                    {
                        QuestionId = questionId,
                        AssignmentId = examId,
                        QuestionType = "ESSAY",
                        Content = "Trình bày lời giải",
                        Score = 10.0m,
                        OrderIndex = 1,
                        Options = []
                    }
                ]
            },
            StudentAnswers = []
        };
    }

    private AssignmentAttempt CreateMcqAttempt(Guid questionId, Guid optionId)
    {
        var examId = Guid.NewGuid();
        return new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            AssignmentId = examId,
            StudentId = _studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            ExpiresAt = DateTime.UtcNow.AddMinutes(40),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                AssignmentId = examId,
                Title = "Đề MCQ",
                TotalScore = 10.0m,
                DurationMinutes = 45,
                Deadline = DateTime.UtcNow.AddHours(2),
                Questions =
                [
                    new AssignmentQuestion
                    {
                        QuestionId = questionId,
                        AssignmentId = examId,
                        QuestionType = "MCQ",
                        Content = "1+1=?",
                        Score = 10.0m,
                        OrderIndex = 1,
                        Options =
                        [
                            new AssignmentQuestionOption
                            {
                                OptionId = optionId,
                                QuestionId = questionId,
                                Content = "2",
                                IsCorrect = true,
                                OrderIndex = 1
                            }
                        ]
                    }
                ]
            },
            StudentAnswers = []
        };
    }
}
