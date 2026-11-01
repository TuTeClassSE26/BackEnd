using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models;

/// <summary>
/// Adapter contract for the AI service's ExamImportResult artifact. Legacy
/// fields remain readable, while documentId/blocks/stem/sequence/answer mirror
/// the actual AI service contract.
/// </summary>
public sealed record ExamImportParsedResult(
    [property: JsonPropertyName("examName")] string? ExamName,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("grade")] string? Grade,
    [property: JsonPropertyName("durationMinutes")] int? DurationMinutes,
    [property: JsonPropertyName("totalScore")] decimal? TotalScore,
    [property: JsonPropertyName("questions")] IReadOnlyList<ExamImportParsedQuestion>? Questions,
    [property: JsonPropertyName("reviewIssues")] IReadOnlyList<ExamImportReviewIssue>? ReviewIssues,
    [property: JsonPropertyName("documentId")] Guid? DocumentId = null,
    [property: JsonPropertyName("blocks")] IReadOnlyList<ExamImportParsedBlock>? Blocks = null,
    [property: JsonPropertyName("processingVersion")] string? ProcessingVersion = null);

public sealed record ExamImportParsedBlock(
    [property: JsonPropertyName("blockId")] Guid BlockId,
    [property: JsonPropertyName("pageNumber")] int PageNumber,
    [property: JsonPropertyName("blockType")] string? BlockType,
    [property: JsonPropertyName("text")] string? Text);

public sealed record ExamImportParsedQuestion(
    [property: JsonPropertyName("questionId")] Guid? QuestionId,
    [property: JsonPropertyName("orderIndex")] int OrderIndex,
    [property: JsonPropertyName("questionType")] string? QuestionType,
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("score")] decimal? Score,
    [property: JsonPropertyName("explanation")] string? Explanation,
    [property: JsonPropertyName("choices")] IReadOnlyList<ExamImportParsedChoice>? Choices,
    [property: JsonPropertyName("options")] IReadOnlyList<ExamImportParsedChoice>? Options,
    [property: JsonPropertyName("reviewIssues")] IReadOnlyList<ExamImportReviewIssue>? ReviewIssues,
    [property: JsonPropertyName("sequence")] int? Sequence = null,
    [property: JsonPropertyName("stem")] string? Stem = null,
    [property: JsonPropertyName("answer")] string? Answer = null,
    [property: JsonPropertyName("answers")] IReadOnlyList<string>? Answers = null,
    [property: JsonPropertyName("image")] string? Image = null,
    [property: JsonPropertyName("sourceBlockIds")] IReadOnlyList<Guid>? SourceBlockIds = null,
    [property: JsonPropertyName("metadata")] IReadOnlyDictionary<string, JsonElement>? Metadata = null,
    [property: JsonPropertyName("rubric")] string? Rubric = null,
    [property: JsonPropertyName("statements")] IReadOnlyList<ExamImportParsedStatement>? Statements = null,
    [property: JsonPropertyName("curriculumNodeId")] Guid? CurriculumNodeId = null,
    [property: JsonPropertyName("cognitiveLevel")] string? CognitiveLevel = null,
    [property: JsonPropertyName("tagSource")] string? TagSource = null,
    [property: JsonPropertyName("tagConfidence")] decimal? TagConfidence = null,
    [property: JsonPropertyName("tagConfirmed")] bool TagConfirmed = false)
{
    /// <summary>
    /// Document position in the exam. AI <c>result.json</c> does not send
    /// <c>orderIndex</c>; callers must fall back to the questions array order.
    /// <see cref="Sequence"/> is the printed Câu number inside a section
    /// (PHẦN I Câu 1 and PHẦN II Câu 1 are both 1) and must not be used here.
    /// </summary>
    public int ResolvedOrderIndex => OrderIndex > 0 ? OrderIndex : 0;

    public string ResolvedContent => !string.IsNullOrWhiteSpace(Stem)
        ? Stem
        : Content ?? string.Empty;

    public IReadOnlyList<ExamImportParsedChoice> ResolvedChoices =>
        Statements is { Count: > 0 } && IsTrueFalseQuestion(QuestionType)
            ? MapStatements(Statements)
            : Choices ?? Options ?? [];

    private static bool IsTrueFalseQuestion(string? questionType) =>
        string.Equals(questionType, "true_false", StringComparison.OrdinalIgnoreCase)
        || string.Equals(questionType, "TRUE_FALSE", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<ExamImportParsedChoice> MapStatements(
        IReadOnlyList<ExamImportParsedStatement> statements)
    {
        var choices = new List<ExamImportParsedChoice>(statements.Count);
        for (var index = 0; index < statements.Count; index++)
        {
            var statement = statements[index];
            var label = string.IsNullOrWhiteSpace(statement.Id)
                ? ((char)('a' + index)).ToString()
                : statement.Id.Trim().ToLowerInvariant();
            choices.Add(new ExamImportParsedChoice(
                OptionId: null,
                Content: statement.Content,
                IsCorrect: statement.IsCorrect ?? false,
                OrderIndex: index + 1,
                Label: label));
        }

        return choices;
    }

    public IReadOnlySet<Guid> ResolvedSourceBlockIds => SourceBlockIds?.ToHashSet() ?? new HashSet<Guid>();
}

public sealed record ExamImportParsedStatement(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("isCorrect")] bool? IsCorrect = null);

public sealed record ExamImportParsedChoice(
    [property: JsonPropertyName("optionId")] Guid? OptionId,
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("isCorrect")] bool IsCorrect = false,
    [property: JsonPropertyName("orderIndex")] int OrderIndex = 0,
    [property: JsonPropertyName("label")] string? Label = null,
    [property: JsonPropertyName("sourceBlockIds")] IReadOnlyList<Guid>? SourceBlockIds = null);

public sealed record ExamImportReviewIssue(
    [property: JsonPropertyName("code")] string? Code,
    [property: JsonPropertyName("message")] string? Message,
    [property: JsonPropertyName("severity")] string? Severity,
    [property: JsonPropertyName("field")] string? Field = null,
    [property: JsonPropertyName("issueId")] Guid? IssueId = null,
    [property: JsonPropertyName("pageNumber")] int? PageNumber = null,
    [property: JsonPropertyName("issueType")] string? IssueType = null,
    [property: JsonPropertyName("status")] string? Status = null,
    [property: JsonPropertyName("blockId")] Guid? BlockId = null)
{
    public string ResolvedCode => !string.IsNullOrWhiteSpace(IssueType)
        ? IssueType
        : Code ?? "unknownIssue";

    public string ResolvedMessage => !string.IsNullOrWhiteSpace(Message)
        ? Message
        : PageNumber is > 0
            ? $"{ResolvedCode} (page {PageNumber})"
            : ResolvedCode;

    public string ResolvedSeverity => string.IsNullOrWhiteSpace(Severity) ? "unknown" : Severity;

    public string? ResolvedField => !string.IsNullOrWhiteSpace(Field)
        ? Field
        : BlockId.HasValue
            ? $"block:{BlockId.Value}"
            : PageNumber is > 0
                ? $"page:{PageNumber}"
                : null;
}
