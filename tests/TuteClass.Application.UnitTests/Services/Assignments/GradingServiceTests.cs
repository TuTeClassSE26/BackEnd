using FluentAssertions;
using TuteClass.Application.Services.Assignments;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class GradingServiceTests
{
    private readonly GradingService _gradingService = new();

    [Fact]
    public void GradeAttempt_AllCorrectAnswers_ReturnsMaxScoreAndAccurateCounts()
    {
        // Arrange
        var q1 = CreateQuestion(score: 5.0m, correctOptIdx: 0);
        var q2 = CreateQuestion(score: 5.0m, correctOptIdx: 1);

        var assignment = new Assignment
        {
            TotalScore = 10.0m,
            Questions = [q1, q2]
        };

        var attempt = new AssignmentAttempt
        {
            Assignment = assignment,
            StudentAnswers =
            [
                new StudentAnswer { QuestionId = q1.QuestionId, SelectedOptionId = q1.Options.First(o => o.IsCorrect).OptionId },
                new StudentAnswer { QuestionId = q2.QuestionId, SelectedOptionId = q2.Options.First(o => o.IsCorrect).OptionId }
            ]
        };

        // Act
        var result = _gradingService.GradeAttempt(attempt);

        // Assert
        result.Score.Should().Be(10.0m);
        result.CorrectCount.Should().Be(2);
        result.WrongCount.Should().Be(0);
        result.UnansweredCount.Should().Be(0);
        result.TotalQuestions.Should().Be(2);
    }

    [Fact]
    public void GradeAttempt_OneCorrectOneWrongOneUnanswered_ComputesCorrectMetrics()
    {
        // Arrange
        var q1 = CreateQuestion(score: 1.0m, correctOptIdx: 0);
        var q2 = CreateQuestion(score: 1.0m, correctOptIdx: 0);
        var q3 = CreateQuestion(score: 1.0m, correctOptIdx: 0);

        var assignment = new Assignment
        {
            TotalScore = 10.0m,
            Questions = [q1, q2, q3]
        };

        var attempt = new AssignmentAttempt
        {
            Assignment = assignment,
            StudentAnswers =
            [
                new StudentAnswer { QuestionId = q1.QuestionId, SelectedOptionId = q1.Options.First(o => o.IsCorrect).OptionId },
                new StudentAnswer { QuestionId = q2.QuestionId, SelectedOptionId = q2.Options.First(o => !o.IsCorrect).OptionId }
                // q3 is unanswered
            ]
        };

        // Act
        var result = _gradingService.GradeAttempt(attempt);

        // Assert
        result.Score.Should().Be(1.0m);
        result.FinalScore.Should().Be(1.0m);
        result.Subtotal.Should().Be(1.0m);
        result.McqEarned.Should().Be(1.0m);
        result.McqMax.Should().Be(3.0m);
        result.CorrectCount.Should().Be(1);
        result.WrongCount.Should().Be(1);
        result.UnansweredCount.Should().Be(1);
        result.TotalQuestions.Should().Be(3);
    }

    [Fact]
    public void GradeAttempt_AllWrong_ReturnsZeroScore()
    {
        // Arrange
        var q1 = CreateQuestion(score: 2.0m, correctOptIdx: 0);
        var assignment = new Assignment
        {
            TotalScore = 10.0m,
            Questions = [q1]
        };

        var attempt = new AssignmentAttempt
        {
            Assignment = assignment,
            StudentAnswers =
            [
                new StudentAnswer { QuestionId = q1.QuestionId, SelectedOptionId = q1.Options.First(o => !o.IsCorrect).OptionId }
            ]
        };

        // Act
        var result = _gradingService.GradeAttempt(attempt);

        // Assert
        result.Score.Should().Be(0.0m);
        result.CorrectCount.Should().Be(0);
        result.WrongCount.Should().Be(1);
        result.UnansweredCount.Should().Be(0);
    }

    [Fact]
    public void GradeAttempt_MissingAssignmentTotal_UsesQuestionScoreSumInsteadOfInventingScale()
    {
        var q1 = CreateQuestion(score: 2.0m, correctOptIdx: 0);
        var q2 = CreateQuestion(score: 3.0m, correctOptIdx: 0);
        var attempt = new AssignmentAttempt
        {
            Assignment = new Assignment { TotalScore = null, Questions = [q1, q2] },
            StudentAnswers =
            [
                new StudentAnswer
                {
                    QuestionId = q1.QuestionId,
                    SelectedOptionId = q1.Options.First(option => option.IsCorrect).OptionId
                }
            ]
        };

        var result = _gradingService.GradeAttempt(attempt);

        result.TotalScore.Should().Be(5.0m);
        result.Score.Should().Be(2.0m);
        result.CorrectCount.Should().Be(1);
        result.UnansweredCount.Should().Be(1);
    }

    [Fact]
    public void GradeAttempt_NoQuestions_ReturnsZeroWithoutDivisionError()
    {
        var attempt = new AssignmentAttempt
        {
            Assignment = new Assignment { TotalScore = null, Questions = [] },
            StudentAnswers = []
        };

        var result = _gradingService.GradeAttempt(attempt);

        result.Score.Should().Be(0.0m);
        result.TotalScore.Should().Be(0.0m);
        result.TotalQuestions.Should().Be(0);
    }

    [Fact]
    public void GradeAttempt_MixedExam_DoesNotScaleMcqToAssignmentTotal()
    {
        var mcq = CreateQuestion(score: 4.0m, correctOptIdx: 0);
        var essay = CreateEssayQuestion(score: 6.0m);
        var attempt = new AssignmentAttempt
        {
            Assignment = new Assignment { TotalScore = 10.0m, Questions = [mcq, essay] },
            StudentAnswers =
            [
                new StudentAnswer
                {
                    QuestionId = mcq.QuestionId,
                    SelectedOptionId = mcq.Options.First(option => option.IsCorrect).OptionId
                },
                new StudentAnswer { QuestionId = essay.QuestionId, AnswerText = "Bài làm" }
            ]
        };

        var result = _gradingService.GradeAttempt(attempt);

        attempt.StudentAnswers.Single(answer => answer.QuestionId == mcq.QuestionId).Score.Should().Be(4.0m);
        attempt.StudentAnswers.Single(answer => answer.QuestionId == essay.QuestionId).Score.Should().BeNull();
        result.McqEarned.Should().Be(4.0m);
        result.McqMax.Should().Be(4.0m);
        result.EssayEarned.Should().Be(0.0m);
        result.PendingEssayCount.Should().Be(1);
        result.FinalScore.Should().BeNull();
        result.Subtotal.Should().Be(4.0m);
        result.Score.Should().Be(0.0m);
    }

    [Fact]
    public void SummarizeAttempt_DoesNotOverwriteEssayScore()
    {
        var mcq = CreateQuestion(score: 4.0m, correctOptIdx: 0);
        var essay = CreateEssayQuestion(score: 6.0m);
        var attempt = new AssignmentAttempt
        {
            Assignment = new Assignment { TotalScore = 10.0m, Questions = [mcq, essay] },
            StudentAnswers =
            [
                new StudentAnswer
                {
                    QuestionId = mcq.QuestionId,
                    SelectedOptionId = mcq.Options.First(option => option.IsCorrect).OptionId,
                    Score = 4.0m
                },
                new StudentAnswer
                {
                    QuestionId = essay.QuestionId,
                    AnswerText = "Bài làm",
                    Score = 5.0m,
                    Feedback = "Rõ"
                }
            ]
        };

        var result = _gradingService.SummarizeAttempt(attempt);

        attempt.StudentAnswers.Single(answer => answer.QuestionId == essay.QuestionId).Score.Should().Be(5.0m);
        attempt.StudentAnswers.Single(answer => answer.QuestionId == essay.QuestionId).Feedback.Should().Be("Rõ");
        result.FinalScore.Should().Be(9.0m);
        result.PendingEssayCount.Should().Be(0);
        result.EssayEarned.Should().Be(5.0m);
    }

    [Fact]
    public void SummarizeAttempt_EssayFileOnly_CountsAsAnsweredPending()
    {
        var essay = CreateEssayQuestion(score: 10.0m);
        var attempt = new AssignmentAttempt
        {
            Assignment = new Assignment { TotalScore = 10.0m, Questions = [essay] },
            StudentAnswers =
            [
                new StudentAnswer
                {
                    QuestionId = essay.QuestionId,
                    Attachments = [new StudentAnswerAttachment { OriginalName = "bai.pdf", FileName = "bai.pdf" }]
                }
            ]
        };

        var result = _gradingService.SummarizeAttempt(attempt);

        result.UnansweredCount.Should().Be(0);
        result.PendingEssayCount.Should().Be(1);
        result.FinalScore.Should().BeNull();
    }

    [Fact]
    public void GradeAttempt_TrueFalseFourStatements_UsesOfficialScale()
    {
        var question = CreateTrueFalseQuestion(1.0m, correctFlags: [true, false, true, false]);
        var options = question.Options.OrderBy(option => option.OrderIndex).ToList();
        var answer = $$"""
        [
          {"optionId":"{{options[0].OptionId}}","value":true},
          {"optionId":"{{options[1].OptionId}}","value":true},
          {"optionId":"{{options[2].OptionId}}","value":true},
          {"optionId":"{{options[3].OptionId}}","value":false}
        ]
        """;
        var attempt = new AssignmentAttempt
        {
            Assignment = new Assignment { TotalScore = 1.0m, Questions = [question] },
            StudentAnswers = [new StudentAnswer { QuestionId = question.QuestionId, AnswerText = answer }]
        };

        var result = _gradingService.GradeAttempt(attempt);

        attempt.StudentAnswers.Single().Score.Should().Be(0.50m);
        result.Score.Should().Be(0.50m);
        result.WrongCount.Should().Be(1);
    }

    [Fact]
    public void GradeAttempt_TrueFalseEightStatements_SplitsScoreEqually()
    {
        var flags = Enumerable.Repeat(true, 8).ToArray();
        var question = CreateTrueFalseQuestion(1.0m, flags);
        var options = question.Options.OrderBy(option => option.OrderIndex).ToList();
        var verdicts = string.Join(",", options.Select((option, index) =>
            $$"""{"optionId":"{{option.OptionId}}","value":{{(index < 4 ? "true" : "false")}}}"""));
        var attempt = new AssignmentAttempt
        {
            Assignment = new Assignment { TotalScore = 1.0m, Questions = [question] },
            StudentAnswers = [new StudentAnswer { QuestionId = question.QuestionId, AnswerText = $"[{verdicts}]" }]
        };

        var result = _gradingService.GradeAttempt(attempt);

        attempt.StudentAnswers.Single().Score.Should().Be(0.50m);
        result.Score.Should().Be(0.50m);
    }

    private static AssignmentQuestion CreateTrueFalseQuestion(decimal score, bool[] correctFlags)
    {
        var questionId = Guid.NewGuid();
        var options = correctFlags.Select((isCorrect, index) => new AssignmentQuestionOption
        {
            OptionId = Guid.NewGuid(),
            QuestionId = questionId,
            Content = $"Ý {index + 1}",
            IsCorrect = isCorrect,
            OrderIndex = index + 1
        }).ToList();
        return new AssignmentQuestion
        {
            QuestionId = questionId,
            Score = score,
            QuestionType = "TRUE_FALSE",
            Content = "Đúng sai",
            Options = options
        };
    }

    private static AssignmentQuestion CreateEssayQuestion(decimal score) =>
        new()
        {
            QuestionId = Guid.NewGuid(),
            Score = score,
            QuestionType = "ESSAY",
            Content = "Essay",
            Options = []
        };

    private static AssignmentQuestion CreateQuestion(decimal score, int correctOptIdx)
    {
        var qId = Guid.NewGuid();
        var opt1 = new AssignmentQuestionOption { OptionId = Guid.NewGuid(), QuestionId = qId, Content = "A", IsCorrect = correctOptIdx == 0, OrderIndex = 1 };
        var opt2 = new AssignmentQuestionOption { OptionId = Guid.NewGuid(), QuestionId = qId, Content = "B", IsCorrect = correctOptIdx == 1, OrderIndex = 2 };

        return new AssignmentQuestion
        {
            QuestionId = qId,
            Score = score,
            QuestionType = "MCQ",
            Content = "Sample Question",
            Options = [opt1, opt2]
        };
    }
}
