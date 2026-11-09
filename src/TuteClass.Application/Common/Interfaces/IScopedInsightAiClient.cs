using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Common.Interfaces;

public interface IScopedInsightAiClient
{
    Task<StructuredAIInsightsResult> GenerateInsightsAsync(
        ScopedInsightRequest request,
        CancellationToken cancellationToken = default);
}
