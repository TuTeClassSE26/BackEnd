using System.Security.Cryptography;
using System.Text;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Content;

/// <summary>
/// Deterministic content (no AI): flashcards and matching pairs from the teacher's approved knowledge cards, falling
/// back to the curriculum tree; quiz questions from the teacher's tagged bank. AI enrichment
/// (AI-Services <c>/api/v1/learning-paths/content</c>) may replace curriculum flashcards later, never card ones.
/// </summary>
public static class LearningContentBuilder
{
    private const int MaxTextLength = 400;

    /// <summary>
    /// Approved knowledge cards of the lesson first (spread over its knowledge nodes), then one curriculum card per
    /// knowledge node that has no card yet, so the deck still covers the whole lesson.
    /// </summary>
    public static FlashcardContent BuildFlashcards(
        PlannerLesson lesson, int requested, IReadOnlyList<KnowledgeCardCandidate>? cards = null)
    {
        var fromCards = PickCards(lesson, cards, requested);
        var covered = fromCards.Select(c => c.KnowledgeNodeId).ToHashSet();
        var items = fromCards
            .Select(c => new FlashcardItem(
                Guid.NewGuid(), c.KnowledgeNodeId, Clip(c.Term), Clip(c.Definition),
                c.Example, c.CommonMistake, c.Hint, KeywordOf(c.Definition, c.BlankKeyword), c.CardId))
            .ToList();
        items.AddRange(lesson.Knowledge
            .Where(k => !covered.Contains(k.NodeId))
            .Take(Math.Max(0, requested - items.Count))
            .Select(k => new FlashcardItem(
                Guid.NewGuid(),
                k.NodeId,
                k.Name,
                Clip(string.IsNullOrWhiteSpace(k.Requirement)
                    ? $"Nêu lại nội dung chính của: {k.Name}"
                    : k.Requirement!))));
        return new FlashcardContent(items);
    }

    /// <summary>
    /// Term ↔ short text (or definition) from approved cards, then term ↔ requirement for knowledge nodes without a
    /// card. Right-hand texts must differ, otherwise the pairing is ambiguous. Fewer than 2 pairs = no game.
    /// </summary>
    public static MatchingContent BuildMatching(
        PlannerLesson lesson, int requested, IReadOnlyList<KnowledgeCardCandidate>? cards = null)
    {
        var pairs = new List<MatchingPair>();
        var rights = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var covered = new HashSet<Guid>();
        foreach (var card in PickCards(lesson, cards, int.MaxValue))
        {
            if (pairs.Count >= requested)
                break;
            var right = Clip(string.IsNullOrWhiteSpace(card.MatchText) ? card.Definition : card.MatchText!);
            if (!rights.Add(right))
                continue;
            pairs.Add(new MatchingPair(Guid.NewGuid(), Guid.NewGuid(), card.KnowledgeNodeId, Clip(card.Term), right, card.CardId));
            covered.Add(card.KnowledgeNodeId);
        }

        foreach (var k in lesson.Knowledge.Where(k => !covered.Contains(k.NodeId) && !string.IsNullOrWhiteSpace(k.Requirement)))
        {
            if (pairs.Count >= requested)
                break;
            var right = Clip(k.Requirement!);
            if (rights.Add(right))
                pairs.Add(new MatchingPair(Guid.NewGuid(), Guid.NewGuid(), k.NodeId, k.Name, right));
        }

        return new MatchingContent(pairs.Count >= 2 ? pairs : []);
    }

    /// <summary>True when any item of the content came from a knowledge card.</summary>
    public static bool UsesCards(FlashcardContent content) => content.Cards.Any(c => c.SourceCardId.HasValue);

    public static bool UsesCards(MatchingContent content) => content.Pairs.Any(p => p.SourceCardId.HasValue);

    /// <summary>
    /// The keyword as written in the definition (same casing), or null when it is missing / not in the definition /
    /// the whole definition (nothing would be left to read around the blank).
    /// </summary>
    public static string? KeywordOf(string definition, string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return null;
        var text = Clip(definition);
        var trimmed = keyword.Trim();
        var index = text.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase);
        if (index < 0 || trimmed.Length >= text.Length)
            return null;
        return text.Substring(index, trimmed.Length);
    }

    /// <summary>Cards on the lesson's knowledge, one knowledge node after the other (round robin), in card order.</summary>
    private static List<KnowledgeCardCandidate> PickCards(
        PlannerLesson lesson, IReadOnlyList<KnowledgeCardCandidate>? cards, int requested)
    {
        if (cards is not { Count: > 0 } || requested <= 0)
            return [];
        var queues = cards
            .GroupBy(c => c.KnowledgeNodeId)
            .ToDictionary(g => g.Key, g => new Queue<KnowledgeCardCandidate>(g));
        var order = lesson.Knowledge.Select(k => k.NodeId).Where(queues.ContainsKey).ToList();
        var picked = new List<KnowledgeCardCandidate>();
        while (order.Count > 0 && picked.Count < requested)
        {
            foreach (var key in order.ToList())
            {
                if (picked.Count >= requested)
                    break;
                var queue = queues[key];
                picked.Add(queue.Dequeue());
                if (queue.Count == 0)
                    order.Remove(key);
            }
        }

        return picked;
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

    public static bool IsUsable(BankQuestionCandidate c) =>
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

    public static QuizQuestion ToQuiz(BankQuestionCandidate c, IReadOnlyDictionary<Guid, Guid> lessonOfKnowledge) =>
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
            LearningContentSources.Bank,
            MatchText: string.IsNullOrWhiteSpace(c.MatchText) ? null : c.MatchText.Trim());

    /// <summary>Most pairs shown at once in the matching game.</summary>
    public const int MaxPairsPerMatchingRound = 6;

    /// <summary>
    /// Round (1-based) of each of <paramref name="count"/> matching pairs, in order: as few rounds as possible with at
    /// most <see cref="MaxPairsPerMatchingRound"/> pairs each, sizes as even as possible and the smaller rounds first
    /// (11 → 5 + 6, 7 → 3 + 4, never 6 + 1).
    /// </summary>
    public static int[] MatchingRounds(int count)
    {
        if (count <= 0)
            return [];
        var rounds = (count + MaxPairsPerMatchingRound - 1) / MaxPairsPerMatchingRound;
        var size = count / rounds;
        var bigger = count % rounds;
        var result = new int[count];
        var index = 0;
        for (var round = 1; round <= rounds; round++)
        {
            var take = size + (round > rounds - bigger ? 1 : 0);
            for (var i = 0; i < take; i++)
                result[index++] = round;
        }

        return result;
    }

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
