using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments;

public sealed class GradingService : IGradingService
{
    public GradingResult GradeAttempt(AssignmentAttempt attempt)
    {
        GradeMcqAnswers(attempt);
        return SummarizeAttempt(attempt);
    }

    public void GradeMcqAnswers(AssignmentAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(attempt.Assignment);

        var answerMap = BuildAnswerMap(attempt);

        foreach (var question in attempt.Assignment.Questions)
        {
            if (!AssignmentQuestionTypes.IsMcq(question))
            {
                continue;
            }

            var questionScore = Math.Max(question.Score, 0.0m);
            if (!answerMap.TryGetValue(question.QuestionId, out var studentAnswer))
            {
                continue;
            }

            if (studentAnswer.SelectedOptionId.HasValue &&
                question.Options.Any(option =>
                    option.IsCorrect && option.OptionId == studentAnswer.SelectedOptionId.Value))
            {
                studentAnswer.Score = questionScore;
                studentAnswer.Feedback = "Chính xác";
            }
            else if (studentAnswer.SelectedOptionId.HasValue)
            {
                studentAnswer.Score = 0.0m;
                studentAnswer.Feedback = "Chưa chính xác";
            }
            else
            {
                studentAnswer.Score = 0.0m;
                studentAnswer.Feedback = "Chưa trả lời";
            }
        }
    }

    public GradingResult SummarizeAttempt(AssignmentAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(attempt.Assignment);

        var questions = attempt.Assignment.Questions.OrderBy(q => q.OrderIndex).ToList();
        var answerMap = BuildAnswerMap(attempt);

        var correctCount = 0;
        var wrongCount = 0;
        var unansweredCount = 0;
        var mcqEarned = 0.0m;
        var mcqMax = 0.0m;
        var essayEarned = 0.0m;
        var essayMax = 0.0m;
        var pendingEssayCount = 0;
        var awardedSum = 0.0m;

        foreach (var question in questions)
        {
            var questionMax = Math.Max(question.Score, 0.0m);
            answerMap.TryGetValue(question.QuestionId, out var studentAnswer);
            var awarded = studentAnswer?.Score;

            if (AssignmentQuestionTypes.IsEssay(question))
            {
                essayMax += questionMax;
                if (awarded is null)
                {
                    pendingEssayCount++;
                    if (!AssignmentQuestionTypes.HasEssayResponse(answerMap, question.QuestionId))
                    {
                        unansweredCount++;
                    }
                }
                else
                {
                    var essayScore = Math.Max(awarded.Value, 0.0m);
                    essayEarned += essayScore;
                    awardedSum += essayScore;
                }

                continue;
            }

            if (AssignmentQuestionTypes.IsMcq(question))
            {
                mcqMax += questionMax;
                if (studentAnswer is not null && studentAnswer.SelectedOptionId.HasValue)
                {
                    var isCorrect = question.Options.Any(option =>
                        option.IsCorrect && option.OptionId == studentAnswer.SelectedOptionId.Value);
                    if (isCorrect)
                    {
                        correctCount++;
                    }
                    else
                    {
                        wrongCount++;
                    }
                }
                else
                {
                    unansweredCount++;
                }

                if (awarded is { } mcqScore)
                {
                    var clamped = Math.Max(mcqScore, 0.0m);
                    mcqEarned += clamped;
                    awardedSum += clamped;
                }

                continue;
            }

            if (awarded is { } otherScore)
            {
                awardedSum += Math.Max(otherScore, 0.0m);
            }
            else
            {
                unansweredCount++;
            }
        }

        var totalScore = attempt.Assignment.TotalScore is > 0
            ? attempt.Assignment.TotalScore.Value
            : questions.Sum(q => Math.Max(q.Score, 0.0m));

        var subtotal = Math.Round(awardedSum, 2);
        decimal? finalScore = pendingEssayCount == 0
            ? Math.Clamp(subtotal, 0.0m, totalScore > 0 ? totalScore : subtotal)
            : null;

        return new GradingResult(
            Score: finalScore ?? 0.0m,
            TotalScore: totalScore,
            CorrectCount: correctCount,
            WrongCount: wrongCount,
            UnansweredCount: unansweredCount,
            TotalQuestions: questions.Count,
            FinalScore: finalScore,
            Subtotal: subtotal,
            McqEarned: Math.Round(mcqEarned, 2),
            McqMax: mcqMax,
            EssayEarned: Math.Round(essayEarned, 2),
            EssayMax: essayMax,
            PendingEssayCount: pendingEssayCount);
    }

    private static Dictionary<Guid, StudentAnswer> BuildAnswerMap(AssignmentAttempt attempt) =>
        attempt.StudentAnswers
            .Where(answer => !answer.IsDeleted)
            .GroupBy(answer => answer.QuestionId)
            .ToDictionary(group => group.Key, group => group.First());
}
