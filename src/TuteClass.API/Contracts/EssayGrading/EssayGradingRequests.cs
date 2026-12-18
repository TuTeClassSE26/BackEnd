using System.Text.Json.Serialization;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.API.Contracts.EssayGrading;

public sealed record GenerateRubricRequest(
    string QuestionContent,
    decimal MaxScore,
    SessionInfoDto? SessionInfo,
    Guid? AssignmentId = null,
    Guid? QuestionId = null,
    string? TeacherFeedback = null,
    object? CurrentRubric = null,
    string? RawSolution = null,
    string? ExistingSolutionKey = null)
{
    public GenerateRubricInput ToInput() => new(QuestionContent, MaxScore, SessionInfo, AssignmentId, QuestionId, TeacherFeedback, CurrentRubric, RawSolution, ExistingSolutionKey);
}

public sealed record SaveRubricRequest(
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
    IReadOnlyList<RubricMethodDto>? Methods = null,
    string? FinalAnswerSource = null,
    string? SolutionMethodName = null,
    IReadOnlyList<string>? ReviewWarnings = null)
{
    public SaveRubricInput ToInput() => new(RubricId, AssignmentId, QuestionId, IsOfficial, SessionInfo, Steps, CoreConcept, FinalAnswer, StrategySteps, CommonPitfalls, Methods, FinalAnswerSource, SolutionMethodName, ReviewWarnings);
}

public sealed record ConfirmRubricRequest(bool ApplyRegrade = false);

public sealed record EvaluateSingleQuestionRequest(
    Guid? AssignmentId,
    Guid? QuestionId,
    string QuestionContent,
    string? StudentAnswerText = null,
    IReadOnlyList<string>? StudentSteps = null,
    RubricDto? Rubric = null,
    SessionInfoDto? SessionInfo = null,
    decimal? MaxScore = null,
    string? ImageUrl = null,
    string? ImageBase64 = null)
{
    public EvaluateSingleQuestionInput ToInput() => new(AssignmentId, QuestionId, QuestionContent, StudentAnswerText, StudentSteps, Rubric, SessionInfo, MaxScore, ImageUrl, ImageBase64);
}

public sealed record GradeSubmissionRequest(
    Guid SubmissionIdOrAttemptId)
{
    public GradeSubmissionInput ToInput() => new(SubmissionIdOrAttemptId);
}

public sealed record StartBatchGradeJobRequest(
    Guid AssignmentId,
    bool IsRegrade = false)
{
    public StartBatchGradeJobInput ToInput() => new(AssignmentId, IsRegrade);
}

public sealed record StudentSubmissionRequest(
    Guid StudentId,
    Guid AssignmentId,
    Guid? QuestionId = null,
    string? AnswerText = null,
    string? ImageUrl = null,
    string? FileName = null)
{
    public StudentSubmissionInput ToInput() => new(StudentId, AssignmentId, QuestionId, AnswerText, ImageUrl, FileName);
}

public sealed record OcrProcessRequest(
    string? ImageUrl = null,
    string? Base64Data = null,
    string? FileName = null)
{
    public OcrProcessInput ToInput() => new(ImageUrl, Base64Data, FileName);
}

public sealed record PublishGradesRequest(
    Guid AssignmentId)
{
    public PublishGradesInput ToInput() => new(AssignmentId);
}

public sealed record BatchRubricGenerateRequest(
    [property: JsonPropertyName("jobId")] object? JobId = null,
    [property: JsonPropertyName("assignmentId")] object? AssignmentId = null,
    [property: JsonPropertyName("questionIds")] IReadOnlyList<object>? QuestionIds = null)
{
    public BatchRubricGenerateInput ToInput() => new(JobId, AssignmentId, QuestionIds);
}

public sealed record UpdateTeacherReferenceRequest(int ExpectedVersion, string Text, IReadOnlyList<Guid> AttachmentIds)
{
    public UpdateTeacherReferenceInput ToInput() => new(ExpectedVersion, Text, AttachmentIds);
}

public sealed record ApproveTeacherReferenceRequest(int ExpectedVersion, Guid JobId, string RawSolution)
{
    public ApproveTeacherReferenceInput ToInput() => new(ExpectedVersion, JobId, RawSolution);
}

public sealed record ReferenceVersionRequest(int ExpectedVersion)
{
    public ReferenceVersionInput ToInput() => new(ExpectedVersion);
}

