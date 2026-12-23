using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Application.Common.Interfaces;

/// <summary>
/// Interface for calling AI Essay Grading FastAPI endpoints directly via HTTP (Action 1 & Action 2).
/// </summary>
public interface IEssayGradingAiClient
{
    Task<TuteClass.Application.Services.EssayGrading.Models.ExtractTeacherReferenceResponse> ExtractTeacherReferenceAsync(
        TuteClass.Application.Services.EssayGrading.Models.ExtractTeacherReferenceRequest request, CancellationToken cancellationToken = default);
    Task<SingleQuestionGradingResponse> EvaluateSingleQuestionAsync(
        SingleQuestionGradingRequest request,
        CancellationToken cancellationToken = default);

    Task<SubmissionQuestionsGradingResponse> EvaluateSubmissionQuestionsAsync(
        SubmissionQuestionsGradingRequest request,
        CancellationToken cancellationToken = default);

    Task<GenerateRubricAiResponse> GenerateRubricAsync(
        GenerateRubricAiRequest request,
        CancellationToken cancellationToken = default);

    Task<StudentOcrAiResponse> OcrStudentAnswerAsync(
        StudentOcrAiRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> IngestOfficialRubricAsync(
        IngestOfficialRubricAiRequest request,
        CancellationToken cancellationToken = default);
}

