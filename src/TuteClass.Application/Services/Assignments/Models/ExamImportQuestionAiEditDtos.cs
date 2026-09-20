namespace TuteClass.Application.Services.Assignments.Models;

public sealed record RequestExamImportQuestionAiEditInput(
    string Prompt,
    string Content,
    string? QuestionType,
    string? Explanation,
    IReadOnlyList<UpdateExamImportChoiceInput> Choices);

public sealed record ExamImportQuestionAiEditAcceptedDto(Guid EditId, string Status);

public sealed record ExamImportQuestionAiEditDto(
    Guid EditId,
    Guid JobId,
    Guid QuestionId,
    string Status,
    string? Warning,
    string? ErrorMessage,
    ExamImportReviewQuestionDto? ProposedQuestion);

public sealed record QuestionEditStoredResult(
    string Content,
    string QuestionType,
    string? Explanation,
    string? Warning,
    decimal Score,
    int OrderIndex,
    IReadOnlyList<ExamImportReviewChoiceDto> Choices);
