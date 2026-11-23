using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Decides which rubric a linked draft/published question should hold when an import review is synced.
/// The review editor autosaves rubrics into <see cref="ExamImportQuestionCorrection"/>, while the assignment
/// question may also be saved directly (rubric API, restored editor). The most recent server-side write wins,
/// so edits made after the first sync are not lost and a newer direct save is not overwritten.
/// </summary>
public static class ImportRubricSync
{
    public static bool ShouldReplaceRubric(AssignmentQuestion existing, ExamImportQuestionCorrection? correction, string? incomingRubric)
    {
        ArgumentNullException.ThrowIfNull(existing);
        if (string.IsNullOrWhiteSpace(incomingRubric)) return false;
        if (string.IsNullOrWhiteSpace(existing.Rubric)) return true;
        if (string.Equals(existing.Rubric, incomingRubric, StringComparison.Ordinal)) return false;
        // Without a correction the incoming rubric is the generated original, never newer than what exists.
        if (correction is null || string.IsNullOrWhiteSpace(correction.Rubric)) return false;
        var correctionAt = correction.UpdatedAt ?? correction.CreatedAt;
        var questionAt = existing.UpdatedAt ?? existing.CreatedAt;
        return correctionAt > questionAt;
    }
}
