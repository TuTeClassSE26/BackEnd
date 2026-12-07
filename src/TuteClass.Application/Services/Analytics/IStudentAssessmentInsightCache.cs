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

    /// <summary>
    /// Latest saved insight for the student/class/scope regardless of date range and fingerprint.
    /// <see cref="StructuredAIInsightsResult.InputHash"/> is the fingerprint it was generated from.
    /// </summary>
    Task<StructuredAIInsightsResult?> TryGetLatestAsync(
        AssessmentScope scope,
        AIInsightScope insightScope,
        string? targetRef,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        AssessmentScope scope,
        StructuredAIInsightsResult result,
        string dataFingerprint,
        CancellationToken cancellationToken = default);
}
