using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Infrastructure.ExternalServices.Ai;

public sealed class ScopedInsightAiClient : IScopedInsightAiClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<ScopedInsightAiClient> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public ScopedInsightAiClient(HttpClient httpClient, ILogger<ScopedInsightAiClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<StructuredAIInsightsResult> GenerateInsightsAsync(
        ScopedInsightRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                "api/v1/student-assessment/comment/v2",
                request,
                JsonOptions,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<StructuredAIInsightsResult>(
                JsonOptions, cancellationToken);

            return result ?? CreateFallback(request, "NULL_RESPONSE");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ScopedInsightAiClient failed for scope {Scope}", request.Scope);
            return CreateFallback(request, ex.Message);
        }
    }

    private static StructuredAIInsightsResult CreateFallback(ScopedInsightRequest request, string reason) =>
        new(
            Scope: request.Scope,
            TargetRef: request.TargetRef,
            Status: AIInsightStatus.FAILED,
            InputHash: string.Empty,
            GeneratedAt: null,
            SchemaVersion: request.SchemaVersion,
            PolicyVersion: request.PolicyVersion,
            GenerationConfigVersion: request.GenerationConfigVersion,
            Insights: [],
            FallbackReason: reason);
}
