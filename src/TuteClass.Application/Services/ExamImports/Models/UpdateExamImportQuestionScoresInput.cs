namespace TuteClass.Application.Services.ExamImports.Models;

public sealed record UpdateExamImportQuestionScoresInput(
    IReadOnlyList<UpdateExamImportQuestionScoreItemInput> Questions);

public sealed record UpdateExamImportQuestionScoreItemInput(
    Guid QuestionId,
    decimal Score);

public sealed record ExamImportQuestionScoresDto(
    Guid JobId,
    decimal TotalScore,
    IReadOnlyList<ExamImportQuestionScoreItemDto> Questions);

public sealed record ExamImportQuestionScoreItemDto(
    Guid QuestionId,
    decimal Score);
