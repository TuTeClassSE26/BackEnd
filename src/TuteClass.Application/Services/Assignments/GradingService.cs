using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments;

public sealed class GradingService : IGradingService
{
    public GradingResult GradeAttempt(AssignmentAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(attempt.Assignment);

        var questions = attempt.Assignment.Questions.OrderBy(q => q.OrderIndex).ToList();
        var answerMap = attempt.StudentAnswers.ToDictionary(a => a.QuestionId);

        var correctCount = 0;
        var wrongCount = 0;
        var unansweredCount = 0;
        var totalEarnedScore = 0.0m;
        var totalMaxScore = 0.0m;

        foreach (var question in questions)
        {
            if (IsEssay(question))
            {
                // Essay is never auto-scored; leave Score/Feedback for manual grading.
                if (!HasEssayResponse(answerMap, question.QuestionId))
                {
                    unansweredCount++;
                }

                continue;
            }

            var questionScore = Math.Max(question.Score, 0.0m);
            totalMaxScore += questionScore;

            if (answerMap.TryGetValue(question.QuestionId, out var studentAnswer) &&
                studentAnswer.SelectedOptionId.HasValue)
            {
                if (question.Options.Any(option =>
                        option.IsCorrect && option.OptionId == studentAnswer.SelectedOptionId.Value))
                {
                    studentAnswer.Score = questionScore;
                    studentAnswer.Feedback = "Chính xác";
                    correctCount++;
                    totalEarnedScore += questionScore;
                }
                else
                {
                    studentAnswer.Score = 0.0m;
                    studentAnswer.Feedback = "Chưa chính xác";
                    wrongCount++;
                }
            }
            else
            {
                unansweredCount++;
                if (studentAnswer is not null)
                {
                    studentAnswer.Score = 0.0m;
                    studentAnswer.Feedback = "Chưa trả lời";
                }
            }
        }

        var assignmentTotalScore = attempt.Assignment.TotalScore is > 0
            ? attempt.Assignment.TotalScore.Value
            : questions.Sum(q => Math.Max(q.Score, 0.0m));

        decimal finalScore;
        if (totalMaxScore > 0)
        {
            finalScore = Math.Round((totalEarnedScore / totalMaxScore) * assignmentTotalScore, 2);
        }
        else
        {
            finalScore = 0.0m;
        }

        finalScore = Math.Clamp(finalScore, 0.0m, assignmentTotalScore);

        return new GradingResult(
            Score: finalScore,
            TotalScore: assignmentTotalScore,
            CorrectCount: correctCount,
            WrongCount: wrongCount,
            UnansweredCount: unansweredCount,
            TotalQuestions: questions.Count);
    }

    private static bool IsEssay(AssignmentQuestion question) =>
        string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase);

    private static bool HasEssayResponse(
        IReadOnlyDictionary<Guid, StudentAnswer> answerMap,
        Guid questionId)
    {
        if (!answerMap.TryGetValue(questionId, out var essayAnswer))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(essayAnswer.AnswerText))
        {
            return true;
        }

        return essayAnswer.Attachments.Any(attachment => !attachment.IsDeleted);
    }
}
