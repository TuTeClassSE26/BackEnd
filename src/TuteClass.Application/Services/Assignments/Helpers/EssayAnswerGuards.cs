using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class EssayAnswerGuards
{
    /// <summary>True when the teacher typed a score by hand that is not yet confirmed: an AI result must not replace it.</summary>
    public static bool HasTeacherTypedScore(StudentAnswer answer) =>
        answer.Score.HasValue && answer.GradedBy == GradedByTypes.TeacherManual;

    /// <summary>AI suggestions may only move an answer to AI_SUGGESTED when no teacher decision exists yet.</summary>
    public static bool CanMarkAiSuggested(StudentAnswer answer) =>
        answer.GradingStatus != GradingStatuses.TeacherConfirmed && !HasTeacherTypedScore(answer);
}
