using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public static class QuestionEditAiContract
{
    public const int SchemaVersion = 1;
    public const string JobType = "ai.question.edit";
    public const string EventType = "QuestionEditRequested";

    public const string RequestedRoutingKey = "question.edit.requested.v1";
    public const string CompletedRoutingKey = "question.edit.completed.v1";
    public const string FailedRoutingKey = "question.edit.failed.v1";
    public const string EventBindingPattern = "question.edit.*.v1";

    public static readonly JsonSerializerOptions JsonOptions = ExamImportAiContract.JsonOptions;

    public static string Serialize(QuestionEditAiCommand command)
        => JsonSerializer.Serialize(command, JsonOptions);
}

public sealed record QuestionEditAiCommand(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("messageId")] Guid MessageId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("jobType")] string JobType,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("requestedAt")] DateTime RequestedAt,
    [property: JsonPropertyName("editId")] Guid EditId,
    [property: JsonPropertyName("questionId")] Guid QuestionId,
    [property: JsonPropertyName("prompt")] string Prompt,
    [property: JsonPropertyName("snapshot")] QuestionEditSnapshot Snapshot,
    [property: JsonPropertyName("imageKeys")] IReadOnlyList<string> ImageKeys,
    [property: JsonPropertyName("previewKey")] string? PreviewKey,
    [property: JsonPropertyName("pageNumber")] int? PageNumber,
    [property: JsonPropertyName("bucket")] string Bucket);

public sealed record QuestionEditSnapshot(
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("questionType")] string QuestionType,
    [property: JsonPropertyName("explanation")] string? Explanation,
    [property: JsonPropertyName("score")] decimal Score,
    [property: JsonPropertyName("orderIndex")] int OrderIndex,
    [property: JsonPropertyName("choices")] IReadOnlyList<QuestionEditChoiceSnapshot> Choices,
    // The construction the current figure is drawn from, its role, and whether an image is shown.
    [property: JsonPropertyName("figureSource")] string? FigureSource = null,
    [property: JsonPropertyName("visualRole")] string? VisualRole = null,
    [property: JsonPropertyName("hasFigure")] bool HasFigure = false,
    // Where the question sits in the curriculum (school grade 1-12, chapter, lesson, level).
    [property: JsonPropertyName("grade")] int? Grade = null,
    [property: JsonPropertyName("chapterName")] string? ChapterName = null,
    [property: JsonPropertyName("lessonName")] string? LessonName = null,
    [property: JsonPropertyName("cognitiveLevel")] string? CognitiveLevel = null,
    [property: JsonPropertyName("knowledgeName")] string? KnowledgeName = null);

public sealed record QuestionEditChoiceSnapshot(
    [property: JsonPropertyName("label")] string? Label,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("isCorrect")] bool IsCorrect,
    [property: JsonPropertyName("orderIndex")] int OrderIndex,
    [property: JsonPropertyName("optionId")] Guid? OptionId = null);

public sealed record QuestionEditCompletedEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("editId")] Guid EditId,
    [property: JsonPropertyName("questionId")] Guid QuestionId,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("resultJson")] QuestionEditResultJson ResultJson);

public sealed record QuestionEditFailedEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("editId")] Guid EditId,
    [property: JsonPropertyName("questionId")] Guid QuestionId,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("errorCode")] string ErrorCode,
    [property: JsonPropertyName("errorMessage")] string ErrorMessage);

public sealed record QuestionEditResultJson(
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("questionType")] string QuestionType,
    [property: JsonPropertyName("explanation")] string? Explanation,
    [property: JsonPropertyName("warning")] string? Warning,
    [property: JsonPropertyName("choices")] IReadOnlyList<QuestionEditChoiceSnapshot> Choices,
    // The teacher asked for a figure or the edited question relies on one.
    [property: JsonPropertyName("needsVisual")] bool NeedsVisual = false,
    // Construction of the figure that matches the edited question, when the AI could write one.
    [property: JsonPropertyName("figureSource")] string? FigureSource = null,
    // What applying the proposal does to the figure: none | keep | redraw | remove (decided by the AI service code).
    [property: JsonPropertyName("figureAction")] string? FigureAction = null,
    // Object key of the SVG the AI drew from FigureSource, shown with the proposal before it is applied.
    [property: JsonPropertyName("figurePreviewKey")] string? FigurePreviewKey = null);
