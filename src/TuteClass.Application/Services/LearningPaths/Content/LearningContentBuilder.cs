using System.Security.Cryptography;
using System.Text;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Content;

/// <summary>
/// Deterministic content (no AI): flashcards and matching pairs from the curriculum tree, quiz questions from the
/// teacher's tagged bank. AI enrichment (AI-Services <c>/api/v1/learning-paths/content</c>) may replace flashcards later.
/// </summary>
public static class LearningContentBuilder
{
    private const int MaxTextLength = 400;

    public static FlashcardContent BuildFlashcards(PlannerLesson lesson, int requested)
    {
        var cards = lesson.Knowledge
            .Take(requested)
            .Select(k => new FlashcardItem(
                Guid.NewGuid(),
                k.NodeId,
                k.Name,
                Clip(string.IsNullOrWhiteSpace(k.Requirement)
                    ? $"Nêu lại nội dung chính của: {k.Name}"
                    : k.Requirement!)))
            .ToList();
        return new FlashcardContent(cards);
    }

    public static MatchingContent BuildMatching(PlannerLesson lesson, int requested)
    {
        var pairs = lesson.Knowledge
            .Where(k => !string.IsNullOrWhiteSpace(k.Requirement))
            .Take(requested)
            .Select(k => new MatchingPair(Guid.NewGuid(), Guid.NewGuid(), k.NodeId, k.Name, Clip(k.Requirement!)))
            .ToList();
        return new MatchingContent(pairs.Count >= 2 ? pairs : []);
    }

    /// <summary>
    /// Picks questions per level. Order of preference: exact level not yet seen by the student → exact level seen →
    /// adjacent level not seen → adjacent level seen → (if <paramref name="allowReuse"/>) already used in this path.
    /// Inside a tier questions are interleaved across knowledge nodes so one node does not take every slot.
    /// </summary>
    public static (IReadOnlyList<QuizQuestion> Questions, int Missing) PickQuestions(
        IReadOnlyList<BankQuestionCandidate> candidates,
        PlannerLesson? lesson,
        IReadOnlyDictionary<Guid, Guid> lessonOfKnowledge,
        IReadOnlyDictionary<CognitiveLevel, int> levelCounts,
        ISet<Guid> usedQuestionIds,
        string seed,
        bool allowReuse = false)
    {
        var knowledgeOrder = lesson is null
            ? candidates.Select(c => c.KnowledgeNodeId).Distinct().ToList()
            : lesson.Knowledge.Select(k => k.NodeId).ToList();
        var allowed = knowledgeOrder.ToHashSet();
        var pool = candidates.Where(c => allowed.Contains(c.KnowledgeNodeId) && IsUsable(c)).ToList();

        var picked = new List<QuizQuestion>();
        var missing = 0;
        foreach (var (level, count) in levelCounts.OrderBy(kv => kv.Key))
        {
            var need = count;
            var tiers = new List<Func<BankQuestionCandidate, bool>>
            {
                c => c.Level == level && !c.SeenByStudent,
                c => c.Level == level,
                c => Math.Abs((int)c.Level - (int)level) == 1 && !c.SeenByStudent,
                c => Math.Abs((int)c.Level - (int)level) == 1
            };

            foreach (var tier in tiers)
            {
                if (need == 0)
                    break;
                foreach (var c in Interleave(pool.Where(c => !usedQuestionIds.Contains(c.QuestionId) && tier(c)), knowledgeOrder, seed).Take(need))
                {
                    usedQuestionIds.Add(c.QuestionId);
                    picked.Add(ToQuiz(c, lessonOfKnowledge));
                    need--;
                }
            }

            if (need > 0 && allowReuse)
            {
                var already = picked.Select(p => p.SourceQuestionId).ToHashSet();
                foreach (var c in Interleave(pool.Where(c => c.Level == level && !already.Contains(c.QuestionId)), knowledgeOrder, seed).Take(need))
                {
                    picked.Add(ToQuiz(c, lessonOfKnowledge));
                    need--;
                }
            }

            missing += need;
        }

        return (picked, missing);
    }

    private static bool IsUsable(BankQuestionCandidate c) =>
        string.Equals(c.Type, "MCQ", StringComparison.OrdinalIgnoreCase)
            ? c.Options.Count >= 2 && c.Options.Any(o => o.IsCorrect)
            : string.Equals(c.Type, "TRUE_FALSE", StringComparison.OrdinalIgnoreCase) && c.Options.Count >= 1;

    private static IEnumerable<BankQuestionCandidate> Interleave(
        IEnumerable<BankQuestionCandidate> source, IReadOnlyList<Guid> knowledgeOrder, string seed)
    {
        var queues = source
            .GroupBy(c => c.KnowledgeNodeId)
            .ToDictionary(g => g.Key, g => new Queue<BankQuestionCandidate>(g.OrderBy(c => StableHash(seed, c.QuestionId))));
        var order = knowledgeOrder.Where(queues.ContainsKey).ToList();
        while (order.Count > 0)
        {
            foreach (var key in order.ToList())
            {
                var queue = queues[key];
                yield return queue.Dequeue();
                if (queue.Count == 0)
                    order.Remove(key);
            }
        }
    }

    private static QuizQuestion ToQuiz(BankQuestionCandidate c, IReadOnlyDictionary<Guid, Guid> lessonOfKnowledge) =>
        new(
            Guid.NewGuid(),
            c.QuestionId,
            c.KnowledgeNodeId,
            lessonOfKnowledge.TryGetValue(c.KnowledgeNodeId, out var lessonId) ? lessonId : null,
            c.Level,
            c.Type.ToUpperInvariant(),
            c.Content,
            c.Options,
            [],
            LearningContentSources.Bank);

    public static string StableHash(string seed, Guid id)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}:{id:N}"));
        return Convert.ToHexString(bytes, 0, 8);
    }

    private static string Clip(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= MaxTextLength ? trimmed : trimmed[..MaxTextLength].TrimEnd() + "…";
    }
}
