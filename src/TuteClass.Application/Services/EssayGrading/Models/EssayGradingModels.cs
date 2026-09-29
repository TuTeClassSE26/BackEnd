using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.EssayGrading.Models;

public sealed record RubricStepDto(
    int StepNumber,
    string Description,
    decimal MaxScore,
    string? SolutionKey = null,
    string? Criteria = null);

public sealed record SessionInfoDto(
    string? ClassName = null,
    string? GradeLevel = null,
    string? Subject = null,
    string? ChapterTitle = null,
    string? LessonTitle = null,
    string? LearningObjectives = null);

public sealed record RubricMethodDto(
    string MethodId,
    string MethodName,
    bool IsPrimary,
    IReadOnlyList<RubricStepDto> Steps);

public sealed record RubricDto(
    Guid RubricId,
    Guid? AssignmentId,
    Guid? QuestionId,
    bool IsOfficial,
    SessionInfoDto? SessionInfo,
    IReadOnlyList<RubricStepDto> Steps,
    decimal TotalScore,
    DateTime UpdatedAt,
    string? CoreConcept = null,
    string? FinalAnswer = null,
    IReadOnlyList<string>? StrategySteps = null,
    IReadOnlyList<string>? CommonPitfalls = null,
    IReadOnlyList<RubricMethodDto>? Methods = null);

public sealed record GenerateRubricInput(
    string QuestionContent,
    decimal MaxScore,
    SessionInfoDto? SessionInfo,
    Guid? AssignmentId = null,
    Guid? QuestionId = null,
    string? TeacherFeedback = null,
    object? CurrentRubric = null,
    string? RawSolution = null,
    string? ExistingSolutionKey = null);


public sealed record SaveRubricInput(
    Guid? RubricId,
    Guid AssignmentId,
    Guid? QuestionId,
    bool IsOfficial,
    SessionInfoDto? SessionInfo,
    IReadOnlyList<RubricStepDto> Steps,
    string? CoreConcept = null,
    string? FinalAnswer = null,
    IReadOnlyList<string>? StrategySteps = null,
    IReadOnlyList<string>? CommonPitfalls = null,
    IReadOnlyList<RubricMethodDto>? Methods = null);

public sealed record ConfirmRubricInput(
    Guid RubricId,
    bool ApplyRegrade);

public sealed record ConfirmRubricResultDto(
    Guid RubricId,
    bool IsOfficial,
    bool RegradeTriggered,
    Guid? BatchJobId,
    string Message);

public sealed record StudentStepDto(
    int StepNumber,
    string Text,
    string? FormulaLatex = null);

public sealed record EvaluateSingleQuestionInput(
    Guid? AssignmentId,
    Guid? QuestionId,
    string QuestionContent,
    string? StudentAnswerText = null,
    IReadOnlyList<string>? StudentSteps = null,
    RubricDto? Rubric = null,
    SessionInfoDto? SessionInfo = null,
    decimal? MaxScore = null,
    string? ImageUrl = null,
    string? ImageBase64 = null);

public sealed record StepEvaluationResultDto(
    int StepNumber,
    string Description,
    decimal MaxScore,
    decimal AwardedScore,
    string Status, // "passed", "partial", "failed"
    string Feedback,
    bool ConsequentialError = false,
    bool IsFirstMeaningfulError = false);

public sealed record SingleQuestionEvaluationResultDto(
    Guid? QuestionId,
    decimal Score,
    decimal MaxScore,
    bool HasOfficialRubric,
    string? Warning,
    bool DetectedAlternativeMethod,
    string GeneralFeedback,
    IReadOnlyList<StepEvaluationResultDto> StepResults);

public sealed record GradeSubmissionInput(
    Guid SubmissionIdOrAttemptId);

public sealed record SubmissionEvaluationResultDto(
    Guid SubmissionIdOrAttemptId,
    Guid StudentId,
    string StudentName,
    decimal TotalScore,
    decimal MaxScore,
    string Status,
    IReadOnlyList<SingleQuestionEvaluationResultDto> EvaluatedQuestions,
    string GeneralFeedback);

public sealed record StartBatchGradeJobInput(
    Guid AssignmentId,
    bool IsRegrade = false);

public sealed record BatchGradeJobStatusDto(
    Guid JobId,
    Guid AssignmentId,
    string Status, // "QUEUED", "PROCESSING", "COMPLETED", "FAILED"
    int CompletedCount,
    int TotalCount,
    int ProgressPercentage,
    DateTime StartedAt,
    DateTime? CompletedAt);

public sealed record StudentSubmissionInput(
    Guid StudentId,
    Guid AssignmentId,
    Guid? QuestionId = null,
    string? AnswerText = null,
    string? ImageUrl = null,
    string? FileName = null);

public sealed record StudentSubmissionResultDto(
    Guid SubmissionId,
    Guid StudentId,
    Guid AssignmentId,
    string Status,
    string? ImageUrl,
    string? ExtractedText,
    IReadOnlyList<StudentStepDto> ExtractedSteps,
    DateTime SubmittedAt);

public sealed record OcrProcessInput(
    string? ImageUrl = null,
    string? Base64Data = null,
    string? FileName = null);

public sealed record OcrProcessResultDto(
    string ExtractedText,
    IReadOnlyList<StudentStepDto> StudentSteps,
    decimal Confidence);

public sealed record PublishGradesInput(
    Guid AssignmentId);

public sealed record PublishGradesResultDto(
    Guid AssignmentId,
    int PublishedCount,
    DateTime PublishedAt);

public sealed record BatchRubricGenerateInput(
    [property: JsonPropertyName("jobId")] object? JobId = null,
    [property: JsonPropertyName("assignmentId")] object? AssignmentId = null,
    [property: JsonPropertyName("questionIds")] IReadOnlyList<object>? QuestionIds = null);

public sealed record BatchRubricGenerateResultDto(
    Guid BatchJobId,
    Guid? JobId,
    Guid? AssignmentId,
    int TotalQuestions,
    string Status,
    string Message);

