using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Content;

/// <summary>Instant feedback for one answer of a practice activity, without the full answer key.</summary>
public sealed record CheckedItem(
    Guid ItemId,
    bool Correct,
    IReadOnlyList<Guid> CorrectOptionIds,
    IReadOnlyDictionary<Guid, bool>? CorrectStatements,
    Guid? CorrectRightId,
    string? Explanation);

/// <summary>
/// Per-answer check used by the game screens (QUIZ and MATCHING only). Records nothing.
/// Tests (CHECKPOINT, PRE_TEST, FINAL_TEST) and flashcards are never checkable: their answers stay hidden until submit.
/// Only the items present in the submission are returned.
/// </summary>
public static class LearningActivityChecker
{
    public static bool IsCheckable(string kind) =>
        kind is LearningActivityKinds.Quiz or LearningActivityKinds.Matching;

    public static IReadOnlyList<CheckedItem> Check(string kind, string contentJson, ActivitySubmission submission)
    {
        if (!IsCheckable(kind))
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only practice activities can be checked");

        var grade = LearningActivityGrader.Grade(kind, contentJson, submission);
        var correct = grade.Items.ToDictionary(i => i.ItemId, i => i.Correct);

        if (kind == LearningActivityKinds.Matching)
        {
            var content = LearningContentJson.Deserialize<MatchingContent>(contentJson) ?? new MatchingContent([]);
            var asked = (submission.Matches ?? []).Select(m => m.LeftId).ToHashSet();
            return content.Pairs
                .Where(p => asked.Contains(p.LeftId))
                .Select(p => new CheckedItem(p.LeftId, correct.GetValueOrDefault(p.LeftId), [], null, p.RightId, null))
                .ToList();
        }

        var quiz = LearningContentJson.Deserialize<QuizContent>(contentJson) ?? new QuizContent([]);
        var answered = (submission.Answers ?? []).Select(a => a.QuestionId).ToHashSet();
        return quiz.Questions
            .Where(q => answered.Contains(q.Id))
            .Select(q =>
            {
                var isTrueFalse = string.Equals(q.Type, "TRUE_FALSE", StringComparison.OrdinalIgnoreCase);
                return new CheckedItem(
                    q.Id,
                    correct.GetValueOrDefault(q.Id),
                    isTrueFalse ? [] : q.Options.Where(o => o.IsCorrect).Select(o => o.Id).ToList(),
                    isTrueFalse ? q.Options.ToDictionary(o => o.Id, o => o.IsCorrect) : null,
                    null,
                    q.Explanation);
            })
            .ToList();
    }
}
