using System.Text.Json;
using System.Text.Json.Serialization;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Content;

// Shapes stored in LearningPathActivity.ContentJson (camelCase). Answers are kept here and stripped by
// LearningContentProjector before anything reaches a student.

/// <param name="Keyword">Part of <see cref="Back"/> hidden in the fill-in-the-blank game; null = the whole back.</param>
/// <param name="SourceCardId">Knowledge card the item was copied from, if any.</param>
public sealed record FlashcardItem(
    Guid Id,
    Guid? KnowledgeNodeId,
    string Front,
    string Back,
    string? Example = null,
    string? CommonMistake = null,
    string? Hint = null,
    string? Keyword = null,
    Guid? SourceCardId = null);

public sealed record FlashcardContent(IReadOnlyList<FlashcardItem> Cards);

public sealed record MatchingPair(
    Guid LeftId, Guid RightId, Guid? KnowledgeNodeId, string Left, string Right, Guid? SourceCardId = null);

public sealed record MatchingContent(IReadOnlyList<MatchingPair> Pairs);

public sealed record QuizOption(Guid Id, string Content, bool IsCorrect);

/// <summary>Snapshot of a bank question. <see cref="Type"/> is MCQ or TRUE_FALSE (statements = options).</summary>
public sealed record QuizQuestion(
    Guid Id,
    Guid SourceQuestionId,
    Guid? KnowledgeNodeId,
    Guid? LessonNodeId,
    CognitiveLevel Level,
    string Type,
    string Content,
    IReadOnlyList<QuizOption> Options,
    IReadOnlyList<string> Hints,
    string? Source = null,
    string? Explanation = null,
    string? MatchText = null);

public sealed record QuizContent(IReadOnlyList<QuizQuestion> Questions);

/// <summary>A tagged MCQ / TRUE_FALSE question from the teacher's published assignments.</summary>
/// <param name="MatchText">Teacher's short answer for the matching game (AssignmentQuestion.MatchingText).</param>
public sealed record BankQuestionCandidate(
    Guid QuestionId,
    Guid KnowledgeNodeId,
    CognitiveLevel Level,
    string Type,
    string Content,
    IReadOnlyList<QuizOption> Options,
    bool SeenByStudent,
    string? MatchText = null,
    bool IsShared = false);

/// <summary>An approved knowledge card of the teacher (LearningKnowledgeCard), ready to build games from.</summary>
public sealed record KnowledgeCardCandidate(
    Guid CardId,
    Guid KnowledgeNodeId,
    string Term,
    string Definition,
    string? MatchText,
    string? BlankKeyword,
    string? Example,
    string? CommonMistake,
    string? Hint);

// ── Submissions and grading ─────────────────────────────────────────────────

public sealed record QuizAnswerSubmission(
    Guid QuestionId,
    IReadOnlyList<Guid>? SelectedOptionIds,
    IReadOnlyDictionary<Guid, bool>? Statements);

public sealed record MatchSubmission(Guid LeftId, Guid RightId);

public sealed record ActivitySubmission(
    IReadOnlyList<QuizAnswerSubmission>? Answers,
    IReadOnlyList<MatchSubmission>? Matches,
    IReadOnlyList<Guid>? KnownCardIds);

public sealed record GradedItem(
    Guid ItemId,
    Guid? KnowledgeNodeId,
    Guid? LessonNodeId,
    CognitiveLevel? Level,
    decimal Earned,
    bool Correct);

public sealed record GradeResult(decimal ScorePercent, IReadOnlyList<GradedItem> Items);

public static class LearningContentJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string? json) where T : class =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, Options);
}
