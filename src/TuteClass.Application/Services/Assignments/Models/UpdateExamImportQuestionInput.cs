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
    string? ExpectedSnapshotHash = null);

public sealed record UpdateExamImportChoiceInput(
    Guid? OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex,
    string? Label = null);
