using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

public interface IStudentAssessmentInsightCache
{
    Task<StructuredAIInsightsResult?> TryGetAsync(
        AssessmentScope scope,
        AIInsightScope insightScope,
        string? targetRef,
        string dataFingerprint,
        string generationConfigVersion,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        AssessmentScope scope,
        StructuredAIInsightsResult result,
        string dataFingerprint,
        CancellationToken cancellationToken = default);
}
