using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.ExternalServices.Ai;

/// <summary>
/// HTTP client stub that will call the external AI service repository.
/// Does not contain OpenAI SDK or prompt logic.
/// </summary>
public sealed class AiServiceClient(
    HttpClient httpClient,
    IOptions<AiServiceOptions> options,
    ILogger<AiServiceClient> logger) : IAiService
{
    public Task<string> GenerateFeedbackAsync(
        string studentContext,
        CancellationToken cancellationToken = default)
        => NotConfiguredAsync(nameof(GenerateFeedbackAsync), cancellationToken);

    public Task<string> SummarizeContentAsync(
        string content,
        CancellationToken cancellationToken = default)
        => NotConfiguredAsync(nameof(SummarizeContentAsync), cancellationToken);

    public Task<string> GenerateAssignmentAsync(
        string topic,
        CancellationToken cancellationToken = default)
        => NotConfiguredAsync(nameof(GenerateAssignmentAsync), cancellationToken);

    public Task<string> QueryWithNaturalLanguageAsync(
        string question,
        CancellationToken cancellationToken = default)
        => NotConfiguredAsync(nameof(QueryWithNaturalLanguageAsync), cancellationToken);

    private Task<string> NotConfiguredAsync(string operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var baseUrl = options.Value.BaseUrl;
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            logger.LogWarning(
                "AI service BaseUrl is not configured. Stub called for {Operation}.",
                operation);
            return Task.FromResult(
                $"[AI stub] {operation} — configure AiService:BaseUrl to call the external AI service.");
        }

        logger.LogInformation(
            "AI service stub invoked for {Operation} against {BaseUrl}. Endpoint wiring pending.",
            operation,
            httpClient.BaseAddress);
        return Task.FromResult(
            $"[AI stub] {operation} — HTTP client ready at {httpClient.BaseAddress}. Wire endpoints when AI API is available.");
    }
}
