namespace TuteClass.Application.Services.Curriculum.Models;

public sealed record TextbookSeriesItemDto(Guid TextbookSeriesId, string Code, string Name);

public sealed record CurriculumTreeDto(
    Guid TextbookSeriesId,
    string SeriesName,
    string? ProgramLabel,
    IReadOnlyList<CurriculumChapterDto> Chapters);

public sealed record CurriculumChapterDto(
    Guid NodeId,
    string Name,
    int SortOrder,
    IReadOnlyList<CurriculumLessonDto> Lessons);

public sealed record CurriculumLessonDto(
    Guid NodeId,
    string Name,
    int SortOrder,
    IReadOnlyList<CurriculumKnowledgeDto> Knowledge);

public sealed record CurriculumKnowledgeDto(
    Guid NodeId,
    string Name,
    string? Requirement,
    int SortOrder,
    string? RequirementLevel = null);

/// <summary>A selected knowledge node with the chapter and lesson it belongs to.</summary>
public sealed record ResolvedCurriculumTopic(Guid NodeId, string Text, string? Chapter = null, string? Lesson = null);

public sealed record ResolvedCurriculumSelection(
    string Chapter,
    IReadOnlyList<string> Topics,
    IReadOnlyList<ResolvedCurriculumTopic> Items);
