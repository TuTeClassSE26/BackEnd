namespace TuteClass.Application.Services.Assignments.Models;

public sealed record UpdateExamImportQuestionInput(
    string Content,
    string? QuestionType,
    decimal? Score,
    int? OrderIndex,
    string? Explanation,
    IReadOnlyList<UpdateExamImportChoiceInput> Choices,
    string? Rubric = null,
    int? ExpectedQuestionVersion = null,
    string? ExpectedSnapshotHash = null,
    bool UpdateTags = false,
    Guid? CurriculumNodeId = null,
    string? CognitiveLevel = null,
    bool TagConfirmed = false,
    string? ExpectedContentRevision = null,
    // The figure that carried the question data cannot be used: publish the item as text. The new
    // content must state the figure data itself; the figure source and any approved image are dropped.
    bool DropFigure = false,
    // Construction of the figure for the edited question (from an applied AI edit); the next figure is drawn from it.
    string? FigureSource = null);

public sealed record UpdateExamImportChoiceInput(
    Guid? OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex,
    string? Label = null);
