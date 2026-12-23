using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

public sealed record AssessmentRawBundle(
    IReadOnlyList<RawAttemptData> Attempts,
    IReadOnlyList<RawSessionData> Sessions,
    IReadOnlyDictionary<Guid, RawCurriculumNode> CurriculumNodes);

/// <summary>
/// Loads DB entities into Raw* contracts for the V2 assessment pipeline.
/// </summary>
public interface IAssessmentRawDataLoader
{
    Task<AssessmentRawBundle> LoadAsync(
        AssessmentScope scope,
        CancellationToken cancellationToken = default);
}
