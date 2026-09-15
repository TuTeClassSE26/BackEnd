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

        const string endpoint = "/api/v1/essay-grading/evaluate-single-question";
        try
        {
            logger.LogInformation(
                "Calling AI Single-Question Grading for SubmissionId={SubmissionId}, QuestionId={QuestionId}",
                request.SubmissionId, request.QuestionId);

            using var response = await httpClient.PostAsJsonAsync(endpoint, request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogError(
                    "AI Single-Question Grading failed with HTTP {StatusCode}: {ErrorBody}",
                    response.StatusCode, errorBody);

                throw new ServiceUnavailableException($"AI service error ({response.StatusCode}): {errorBody}");
            }

            var result = await response.Content.ReadFromJsonAsync<SingleQuestionGradingResponse>(JsonOptions, cancellationToken);
            if (result is null)
            {
                throw new ServiceUnavailableException("AI Service returned empty evaluation result.");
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
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để chấm câu hỏi tự luận.");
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
            if (result is null)
            {
                throw new ServiceUnavailableException("AI Service returned empty evaluation result for submission.");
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
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để chấm toàn bộ bài thi.");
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
