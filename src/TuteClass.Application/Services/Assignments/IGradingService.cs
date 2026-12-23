using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments;

public sealed record GradingResult(
    decimal Score,
    decimal TotalScore,
    int CorrectCount,
    int WrongCount,
    int UnansweredCount,
    int TotalQuestions,
    decimal? FinalScore = null,
    decimal Subtotal = 0,
    decimal McqEarned = 0,
    decimal McqMax = 0,
    decimal EssayEarned = 0,
    decimal EssayMax = 0,
    int PendingEssayCount = 0);

public interface IGradingService
{
    /// <summary>
    /// Writes MCQ <see cref="StudentAnswer.Score"/> in memory. Does not touch ESSAY scores.
    /// </summary>
    void GradeMcqAnswers(AssignmentAttempt attempt);

    /// <summary>
    /// Writes đúng/sai <see cref="StudentAnswer.Score"/> from per-statement verdicts.
    /// </summary>
    void GradeTrueFalseAnswers(AssignmentAttempt attempt);

    /// <summary>
    /// Read-only summary from persisted question scores. No scoring side effects.
    /// </summary>
    GradingResult SummarizeAttempt(AssignmentAttempt attempt);

    /// <summary>
    /// Grades MCQ answers then summarizes. Used by MCQ-only submit/timeout.
    /// </summary>
    GradingResult GradeAttempt(AssignmentAttempt attempt);
}
