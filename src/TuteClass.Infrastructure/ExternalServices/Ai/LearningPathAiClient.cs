using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.LearningPaths.Models;

namespace TuteClass.Infrastructure.ExternalServices.Ai;

/// <summary>Calls AI-Services <c>/api/v1/learning-paths/*</c>. Mirror: AI-Services/app/schemas/learning_paths.py.</summary>
public sealed class LearningPathAiClient(
    HttpClient httpClient,
    IOptions<AiServiceOptions> options,
    ILogger<LearningPathAiClient> logger) : ILearningPathAiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public Task<LearningPathAiResponse> GenerateContentAsync(
        LearningPathAiRequest request, CancellationToken cancellationToken = default) =>
        PostAsync(
            "/api/v1/learning-paths/content", request, new LearningPathAiResponse(null, [], []),
            "Không tạo được nội dung AI cho lộ trình.", cancellationToken);

    public Task<LearningPathAiHintResponse> GenerateHintsAsync(
        LearningPathAiHintRequest request, CancellationToken cancellationToken = default) =>
        PostAsync(
            "/api/v1/learning-paths/hints", request, new LearningPathAiHintResponse([]),
            "Không tạo được gợi ý bằng AI.", cancellationToken);

    public Task<LearningPathAiQuestionResponse> GenerateQuestionsAsync(
        LearningPathAiQuestionRequest request, CancellationToken cancellationToken = default) =>
        PostAsync(
            "/api/v1/learning-paths/questions", request, new LearningPathAiQuestionResponse([]),
            "Không sinh được câu hỏi bằng AI.", cancellationToken);

    private async Task<TResponse> PostAsync<TRequest, TResponse>(
        string path, TRequest request, TResponse empty, string failure, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(options.Value.BaseUrl))
            throw new ServiceUnavailableException("Dịch vụ AI cho lộ trình chưa được cấu hình.");

        try
        {
            using var response = await httpClient.PostAsJsonAsync(path, request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Learning path AI call {Path} failed with HTTP {StatusCode}.", path, (int)response.StatusCode);
                throw new ServiceUnavailableException(failure);
            }

            return await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions, cancellationToken) ?? empty;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Learning path AI call {Path} failed.", path);
            throw new ServiceUnavailableException(failure);
        }
    }
}
