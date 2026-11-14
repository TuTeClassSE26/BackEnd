using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Content;

/// <summary>Server-side grading. The client never receives answers before an activity is finished.</summary>
public static class LearningActivityGrader
{
    public static GradeResult Grade(string kind, string contentJson, ActivitySubmission submission)
    {
        return kind switch
        {
            LearningActivityKinds.Flashcard => GradeFlashcards(contentJson, submission),
            LearningActivityKinds.Matching => GradeMatching(contentJson, submission),
            LearningActivityKinds.Quiz or LearningActivityKinds.Checkpoint or LearningActivityKinds.FinalTest
                or LearningActivityKinds.PreTest =>
                GradeQuiz(contentJson, submission),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown activity kind")
        };
    }

    /// <summary>Not gated: the score is the share of cards the student marked as remembered.</summary>
    private static GradeResult GradeFlashcards(string contentJson, ActivitySubmission submission)
    {
        var content = LearningContentJson.Deserialize<FlashcardContent>(contentJson) ?? new FlashcardContent([]);
        if (content.Cards.Count == 0)
            return new GradeResult(100m, []);
        var known = (submission.KnownCardIds ?? []).ToHashSet();
        var items = content.Cards
            .Select(c => new GradedItem(c.Id, c.KnowledgeNodeId, null, null, known.Contains(c.Id) ? 1m : 0m, known.Contains(c.Id)))
            .ToList();
        return new GradeResult(Percent(items), items);
    }

    private static GradeResult GradeMatching(string contentJson, ActivitySubmission submission)
    {
        var content = LearningContentJson.Deserialize<MatchingContent>(contentJson) ?? new MatchingContent([]);
        if (content.Pairs.Count == 0)
            return new GradeResult(100m, []);
        var chosen = (submission.Matches ?? [])
            .GroupBy(m => m.LeftId)
            .ToDictionary(g => g.Key, g => g.Last().RightId);
        var items = content.Pairs
            .Select(p =>
            {
                var correct = chosen.TryGetValue(p.LeftId, out var right) && right == p.RightId;
                return new GradedItem(p.LeftId, p.KnowledgeNodeId, null, null, correct ? 1m : 0m, correct);
            })
            .ToList();
        return new GradeResult(Percent(items), items);
    }

    private static GradeResult GradeQuiz(string contentJson, ActivitySubmission submission)
    {
        var content = LearningContentJson.Deserialize<QuizContent>(contentJson) ?? new QuizContent([]);
        if (content.Questions.Count == 0)
            return new GradeResult(100m, []);
        var answers = (submission.Answers ?? [])
            .GroupBy(a => a.QuestionId)
            .ToDictionary(g => g.Key, g => g.Last());

        var items = content.Questions.Select(q =>
        {
            answers.TryGetValue(q.Id, out var answer);
            var earned = string.Equals(q.Type, "TRUE_FALSE", StringComparison.OrdinalIgnoreCase)
                ? GradeTrueFalse(q, answer)
                : GradeMcq(q, answer);
            return new GradedItem(q.Id, q.KnowledgeNodeId, q.LessonNodeId, q.Level, earned, earned >= 1m);
        }).ToList();
        return new GradeResult(Percent(items), items);
    }

    private static decimal GradeMcq(QuizQuestion question, QuizAnswerSubmission? answer)
    {
        var selected = (answer?.SelectedOptionIds ?? []).ToHashSet();
        if (selected.Count == 0)
            return 0m;
        var correct = question.Options.Where(o => o.IsCorrect).Select(o => o.Id).ToHashSet();
        return selected.SetEquals(correct) ? 1m : 0m;
    }

    /// <summary>Partial credit: share of statements judged correctly. Unanswered statements count as wrong.</summary>
    private static decimal GradeTrueFalse(QuizQuestion question, QuizAnswerSubmission? answer)
    {
        if (question.Options.Count == 0)
            return 0m;
        var verdicts = answer?.Statements ?? new Dictionary<Guid, bool>();
        var right = question.Options.Count(o => verdicts.TryGetValue(o.Id, out var v) && v == o.IsCorrect);
        return Math.Round((decimal)right / question.Options.Count, 4);
    }

    private static decimal Percent(IReadOnlyList<GradedItem> items) =>
        items.Count == 0 ? 100m : Math.Round(items.Sum(i => i.Earned) / items.Count * 100m, 2);
}
