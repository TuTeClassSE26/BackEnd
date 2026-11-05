using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// V2 service: orchestrates 4-tier assessment pipeline.
/// </summary>
public sealed class StudentAssessmentServiceV2
{
    private readonly AssessmentDataNormalizer _normalizer;
    private readonly StudentAnalyticsCalculator _calculator;
    private readonly StudentAssessmentProcessor _processor;
    private readonly AiInputProjector _aiProjector;
    private readonly IScopedInsightAiClient _aiClient;
    private readonly ILogger<StudentAssessmentServiceV2> _logger;

    public StudentAssessmentServiceV2(
        AssessmentDataNormalizer normalizer,
        StudentAnalyticsCalculator calculator,
        StudentAssessmentProcessor processor,
        AiInputProjector aiProjector,
        IScopedInsightAiClient aiClient,
        ILogger<StudentAssessmentServiceV2> logger)
    {
        _normalizer = normalizer;
        _calculator = calculator;
        _processor = processor;
        _aiProjector = aiProjector;
        _aiClient = aiClient;
        _logger = logger;
    }

    public (StudentAnalyticalProfile Analytics, StudentAssessmentProfileV2 Assessment) EvaluateAssessment(
        AssessmentScope scope,
        IReadOnlyList<RawAttemptData> attempts,
        IReadOnlyList<RawSessionData> sessions,
        IReadOnlyDictionary<Guid, RawCurriculumNode> curriculumNodes)
    {
        var dataset = _normalizer.Normalize(scope, attempts, sessions, curriculumNodes);
        var analytics = _calculator.Calculate(dataset);
        var assessment = _processor.Evaluate(analytics);
        return (analytics, assessment);
    }

    public async Task<StructuredAIInsightsResult> GenerateInsightsAsync(
        StudentAnalyticalProfile analytics,
        StudentAssessmentProfileV2 assessment,
        AIInsightScope scope,
        string? targetRef,
        CancellationToken ct = default)
    {
        var request = _aiProjector.BuildRequest(assessment, analytics, scope, targetRef);
        var inputHash = _aiProjector.ComputeCanonicalHash(request);

        _logger.LogInformation(
            "Generating AI insights scope={Scope} targetRef={TargetRef} hash={Hash}",
            scope, targetRef, inputHash[..Math.Min(8, inputHash.Length)]);

        var result = await _aiClient.GenerateInsightsAsync(request, ct);
        return result with { InputHash = inputHash };
    }
}
