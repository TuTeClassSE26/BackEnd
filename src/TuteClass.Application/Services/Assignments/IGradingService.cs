using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments;

public sealed record GradingResult(
    decimal Score,
    decimal TotalScore,
    int CorrectCount,
    int WrongCount,
    int UnansweredCount,
    int TotalQuestions);

public interface IGradingService
{
    GradingResult GradeAttempt(AssignmentAttempt attempt);
}
