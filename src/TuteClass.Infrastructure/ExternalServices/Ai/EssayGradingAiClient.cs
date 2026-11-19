using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Infrastructure.ExternalServices.Ai;

public sealed class EssayGradingAiClient(
    HttpClient httpClient,
    IOptions<AiServiceOptions> options,
    ILogger<EssayGradingAiClient> logger) : IEssayGradingAiClient
{
    public async Task<TuteClass.Application.Services.EssayGrading.Models.ExtractTeacherReferenceResponse> ExtractTeacherReferenceAsync(
        TuteClass.Application.Services.EssayGrading.Models.ExtractTeacherReferenceRequest request, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        try
        {
            using var response = await httpClient.PostAsJsonAsync("/api/v1/essay-grading/extract-teacher-reference", request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new ServiceUnavailableException($"Teacher-reference extraction failed ({(int)response.StatusCode}).");
            return await response.Content.ReadFromJsonAsync<TuteClass.Application.Services.EssayGrading.Models.ExtractTeacherReferenceResponse>(JsonOptions, cancellationToken)
                ?? throw new ServiceUnavailableException("AI returned an empty teacher-reference response.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new ServiceUnavailableException("Teacher-reference extraction is unavailable. Retry the current revision.");
        }
    }
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<SingleQuestionGradingResponse> EvaluateSingleQuestionAsync(
        SingleQuestionGradingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        EnsureConfigured();

        string[] endpoints = ["/api/v1/essay-grading/grade-single-question", "/api/v1/essay-grading/evaluate-single-question"];
        HttpResponseMessage? response = null;
        string? lastErrorBody = null;

        foreach (var endpoint in endpoints)
        {
            try
            {
                logger.LogInformation(
                    "Calling AI Single-Question Grading at {Endpoint} for SubmissionId={SubmissionId}, QuestionId={QuestionId}",
                    endpoint, request.SubmissionId, request.QuestionId);

                var res = await httpClient.PostAsJsonAsync(endpoint, request, JsonOptions, cancellationToken);
                if (res.IsSuccessStatusCode)
                {
                    response = res;
                    break;
                }

                if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    res.Dispose();
                    continue;
                }

                lastErrorBody = await res.Content.ReadAsStringAsync(cancellationToken);
                var statusCode = res.StatusCode;
                res.Dispose();
                logger.LogError("AI Single-Question Grading failed with HTTP {StatusCode}: {ErrorBody}", statusCode, lastErrorBody);
                throw new ServiceUnavailableException($"AI service error ({statusCode}): {lastErrorBody}");
            }
            catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException and not OperationCanceledException)
            {
                logger.LogWarning(ex, "Failed attempt calling AI Service at {Endpoint}", endpoint);
            }
        }

        if (response is null)
        {
            throw new ServiceUnavailableException(lastErrorBody ?? "Không thể kết nối đến AI Service để chấm câu hỏi tự luận.");
        }

        using (response)
        {
            var result = await response.Content.ReadFromJsonAsync<SingleQuestionGradingResponse>(JsonOptions, cancellationToken);
            if (result?.Result is null || result.Result.StepEvaluations is null)
            {
                throw new ServiceUnavailableException("AI Service returned missing evaluation result or step evaluations.");
            }

            if (!string.Equals(result.SubmissionId, request.SubmissionId, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(result.QuestionId, request.QuestionId, StringComparison.OrdinalIgnoreCase))
                throw new ServiceUnavailableException("AI Service returned mismatched evaluation identities.");
            return result;
        }
    }

    public async Task<SubmissionQuestionsGradingResponse> EvaluateSubmissionQuestionsAsync(
        SubmissionQuestionsGradingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        EnsureConfigured();

        const string endpoint = "/api/v1/essay-grading/evaluate-submission-questions";
        try
        {
            logger.LogInformation(
                "Calling AI Submission Questions Grading for SubmissionId={SubmissionId}, QuestionCount={Count}",
                request.SubmissionId, request.Questions.Count);

            using var response = await httpClient.PostAsJsonAsync(endpoint, request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogError(
                    "AI Submission Questions Grading failed with HTTP {StatusCode}: {ErrorBody}",
                    response.StatusCode, errorBody);

                throw new ServiceUnavailableException($"AI service error ({response.StatusCode}): {errorBody}");
            }

            var result = await response.Content.ReadFromJsonAsync<SubmissionQuestionsGradingResponse>(JsonOptions, cancellationToken);
            if (result?.Results is null)
            {
                throw new ServiceUnavailableException("AI Service returned missing evaluation results for submission.");
            }

            var expectedIds = request.Questions.Select(q => q.QuestionId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var actualIds = result.Results.Select(q => q.QuestionId).ToList();
            if (!string.Equals(result.SubmissionId, request.SubmissionId, StringComparison.OrdinalIgnoreCase)
                || result.TotalQuestions != expectedIds.Count || actualIds.Count != expectedIds.Count
                || actualIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != actualIds.Count
                || !expectedIds.SetEquals(actualIds) || result.Results.Any(q => q.StepEvaluations is null))
                throw new ServiceUnavailableException("AI Service returned mismatched submission evaluation identities.");
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException)
        {
            logger.LogError(ex, "Exception communicating with AI Service at {Endpoint}", endpoint);
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để chấm toàn bộ bài thi.");
        }
    }

    public async Task<GenerateRubricAiResponse> GenerateRubricAsync(
        GenerateRubricAiRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        EnsureConfigured();

        const string endpoint = "/api/v1/essay-grading/generate-rubric";
        try
        {
            logger.LogInformation(
                "Calling AI RAG Rubric Generation for problem length {Length}, max_score {MaxScore}",
                request.QuestionContent?.Length ?? 0, request.MaxScore);

            using var response = await httpClient.PostAsJsonAsync(endpoint, request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning(
                    "AI Rubric Generation failed with HTTP {StatusCode}: {ErrorBody}",
                    response.StatusCode, errorBody);

                throw new ServiceUnavailableException($"AI service error ({response.StatusCode}): {errorBody}");
            }

            var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogInformation("AI Service returned raw rubric JSON: {RawJson}", rawJson);

            var result = JsonSerializer.Deserialize<GenerateRubricAiResponse>(rawJson, JsonOptions);
            if (result is null)
            {
                throw new ServiceUnavailableException("AI Service returned empty rubric response.");
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException)
        {
            logger.LogError(ex, "Exception communicating with AI Service at {Endpoint}", endpoint);
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để tạo barem tự luận.");
        }
    }

    public async Task<StudentOcrAiResponse> OcrStudentAnswerAsync(
        StudentOcrAiRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        EnsureConfigured();

        const string endpoint = "/api/v1/essay-grading/ocr-student-answer";
        try
        {
            logger.LogInformation(
                "Calling AI OCR Student Answer for QuestionId={QuestionId}, HasUrl={HasUrl}, HasBase64={HasBase64}",
                request.QuestionId, !string.IsNullOrWhiteSpace(request.ImageUrl), !string.IsNullOrWhiteSpace(request.ImageBase64));

            using var response = await httpClient.PostAsJsonAsync(endpoint, request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogError(
                    "AI OCR Student Answer failed with HTTP {StatusCode}: {ErrorBody}",
                    response.StatusCode, errorBody);

                throw new ServiceUnavailableException($"AI OCR service error ({response.StatusCode}): {errorBody}");
            }

            var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogInformation("AI OCR response raw JSON: {RawJson}", rawJson);

            var result = JsonSerializer.Deserialize<StudentOcrAiResponse>(rawJson, JsonOptions);
            if (result is null)
            {
                throw new ServiceUnavailableException("AI Service returned empty OCR response.");
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException)
        {
            logger.LogError(ex, "Exception communicating with AI Service at {Endpoint}", endpoint);
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để bóc tách OCR bài làm của học sinh.");
        }
    }

    public async Task<bool> IngestOfficialRubricAsync(
        IngestOfficialRubricAiRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        EnsureConfigured();

        const string endpoint = "/api/v1/essay-grading/ingest-official-rubric";
        try
        {
            logger.LogInformation(
                "Calling AI Ingest Official Rubric for QuestionId={QuestionId}, IsOfficial={IsOfficial}",
                request.QuestionId, request.IsOfficial);

            // official_solution and topic are non-nullable strings on the AI side.
            var payload = request with
            {
                OfficialSolution = request.OfficialSolution ?? string.Empty,
                Topic = string.IsNullOrWhiteSpace(request.Topic) ? "Tổng hợp" : request.Topic,
            };

            using var response = await httpClient.PostAsJsonAsync(endpoint, payload, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning(
                    "AI Ingest Official Rubric warning HTTP {StatusCode}: {ErrorBody}",
                    response.StatusCode, errorBody);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Exception communicating with AI Service at {Endpoint}", endpoint);
            // Non-blocking error for RAG sync
            return false;
        }
    }


    private void EnsureConfigured()
    {
        if (httpClient.BaseAddress == null && string.IsNullOrWhiteSpace(options.Value.BaseUrl))
        {
            throw new BadRequestException("AI Service BaseUrl chưa được cấu hình trong hệ thống.", "AI_SERVICE_UNCONFIGURED");
        }
    }
}
