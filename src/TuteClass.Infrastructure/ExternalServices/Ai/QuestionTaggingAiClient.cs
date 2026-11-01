using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Infrastructure.ExternalServices.Ai;

public sealed class QuestionTaggingAiClient(
    HttpClient httpClient,
    IOptions<AiServiceOptions> options,
    ILogger<QuestionTaggingAiClient> logger) : IQuestionTagger
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<QuestionTaggingResult> TagAsync(
        QuestionTaggingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(options.Value.BaseUrl))
        {
            throw new ServiceUnavailableException("Dịch vụ gắn thẻ câu hỏi chưa được cấu hình.");
        }

        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                "/api/v1/question-tagging/tag",
                request,
                JsonOptions,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Question tagging failed with HTTP {StatusCode}.", (int)response.StatusCode);
                throw new ServiceUnavailableException("Không gắn được thẻ cho các câu đã tách.");
            }

            return await response.Content.ReadFromJsonAsync<QuestionTaggingResult>(JsonOptions, cancellationToken)
                ?? new QuestionTaggingResult([]);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Question tagging request failed.");
            throw new ServiceUnavailableException("Không gắn được thẻ cho các câu đã tách.");
        }
    }
}
