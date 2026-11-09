using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.ExternalServices.Ai;

public sealed class StudentAssessmentCommentAiClient(
    HttpClient httpClient,
    IOptions<AiServiceOptions> options,
    ILogger<StudentAssessmentCommentAiClient> logger) : IStudentAssessmentCommentAiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<object> GenerateCommentAsync(
        object assessmentInput,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assessmentInput);
        if (string.IsNullOrWhiteSpace(options.Value.BaseUrl))
        {
            throw new ServiceUnavailableException("Dịch vụ nhận xét đánh giá học sinh chưa được cấu hình.");
        }

        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                "/api/v1/student-assessment/comment",
                new { input = assessmentInput },
                JsonOptions,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Student assessment comment failed with HTTP {StatusCode}.",
                    (int)response.StatusCode);
                throw new ServiceUnavailableException("Không tạo được nhận xét đánh giá học sinh.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return JsonSerializer.Deserialize<object>(doc.RootElement.GetRawText(), JsonOptions)
                ?? new { };
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Student assessment comment request failed.");
            throw new ServiceUnavailableException("Không tạo được nhận xét đánh giá học sinh.");
        }
    }
}
