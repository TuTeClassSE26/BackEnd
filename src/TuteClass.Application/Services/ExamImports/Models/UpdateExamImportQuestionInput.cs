namespace TuteClass.Application.Services.ExamImports.Models;

public sealed record UpdateExamImportQuestionInput(
    string Content,
    string? QuestionType,
    decimal? Score,
    int? OrderIndex,
    string? Explanation,
    IReadOnlyList<UpdateExamImportChoiceInput> Choices);

public sealed record UpdateExamImportChoiceInput(
    Guid? OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex,
    string? Label = null);
