namespace TuteClass.Application.Services.Assignments.Models;

public sealed record QuestionTagCatalogItem(
    Guid KnowledgeNodeId,
    string ChapterName,
    string LessonName,
    string KnowledgeName,
    string? Requirement);

public sealed record QuestionTagStem(Guid QuestionId, string Stem);

public sealed record QuestionTaggingRequest(
    IReadOnlyList<QuestionTagCatalogItem> Catalog,
    IReadOnlyList<QuestionTagStem> Questions);

public sealed record QuestionTagSuggestion(
    Guid QuestionId,
    Guid? KnowledgeNodeId,
    string? CognitiveLevel,
    decimal? Confidence);

public sealed record QuestionTaggingResult(IReadOnlyList<QuestionTagSuggestion> Tags);
