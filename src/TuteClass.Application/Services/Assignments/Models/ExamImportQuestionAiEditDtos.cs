namespace TuteClass.Application.Services.Assignments.Models;

public sealed record RequestExamImportQuestionAiEditInput(
    string Prompt,
    string Content,
    string? QuestionType,
    string? Explanation,
    IReadOnlyList<UpdateExamImportChoiceInput> Choices,
    // Set when the teacher keeps prompting on an unapplied proposal: the figure that proposal would draw.
    QuestionFigureInput? Figure = null,
    // Curriculum tags of the question: a harder figure only uses this chapter and earlier ones.
    string? ChapterName = null,
    string? LessonName = null,
    string? CognitiveLevel = null,
    // The learning requirement ("Yêu cầu cần đạt") the question tests.
    string? KnowledgeName = null);

public sealed record QuestionFigureInput(string? FigureSource, bool HasFigure);

public sealed record ExamImportQuestionAiEditAcceptedDto(Guid EditId, string Status);

public sealed record ExamImportQuestionAiEditDto(
    Guid EditId,
    Guid JobId,
    Guid QuestionId,
    string Status,
    string? Warning,
    string? ErrorMessage,
    ExamImportReviewQuestionDto? ProposedQuestion,
    // After applying the proposal the client should generate a figure for the question.
    bool NeedsVisual = false,
    // Sent back with the applied proposal so the new figure is drawn from the edited data.
    string? FigureSource = null,
    // none | keep (wording edit, the figure still fits) | redraw | remove.
    string FigureAction = "none",
    // Short-lived URL of the drawn figure preview (redraw only).
    string? FigurePreviewUrl = null);

public sealed record QuestionEditStoredResult(
    string Content,
    string QuestionType,
    string? Explanation,
    string? Warning,
    decimal Score,
    int OrderIndex,
    IReadOnlyList<ExamImportReviewChoiceDto> Choices,
    bool NeedsVisual = false,
    string? FigureSource = null,
    string? FigureAction = null,
    string? FigurePreviewKey = null);
