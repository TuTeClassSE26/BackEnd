using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// V2 service: orchestrates Normalize → Analyze → Assess → AI insights (cached).
/// </summary>
public sealed class StudentAssessmentServiceV2(
    AssessmentDataNormalizer normalizer,
    StudentAnalyticsCalculator calculator,
    StudentAssessmentProcessor processor,
    AiInputProjector aiProjector,
    IAssessmentRawDataLoader rawDataLoader,
    IScopedInsightAiClient aiClient,
    IStudentAssessmentInsightCache insightCache,
    ILogger<StudentAssessmentServiceV2> logger,
    TuteClass.Application.Services.AiCredits.IAiCreditService? aiCredits = null,
    TuteClass.Application.IRepository.IClassRepository? classes = null)
{
    /// <summary>In-process single-flight for identical insight keys (§7).</summary>
    private static readonly ConcurrentDictionary<string, Task<StructuredAIInsightsResult>> InFlight = new();

    public async Task<(StudentAnalyticalProfile Analytics, StudentAssessmentProfileV2 Assessment, UnifiedAssessmentDataset Dataset)>
        EvaluateAsync(AssessmentScope scope, CancellationToken cancellationToken = default)
    {
        var bundle = await rawDataLoader.LoadAsync(scope, cancellationToken);
        var dataset = normalizer.Normalize(scope, bundle.Attempts, bundle.Sessions, bundle.CurriculumNodes);
        var analytics = calculator.Calculate(dataset);
        var assessment = processor.Evaluate(analytics);
        return (analytics, assessment, dataset);
    }

    public (StudentAnalyticalProfile Analytics, StudentAssessmentProfileV2 Assessment) EvaluateAssessment(
        AssessmentScope scope,
        IReadOnlyList<RawAttemptData> attempts,
        IReadOnlyList<RawSessionData> sessions,
        IReadOnlyDictionary<Guid, RawCurriculumNode> curriculumNodes)
    {
        var dataset = normalizer.Normalize(scope, attempts, sessions, curriculumNodes);
        var analytics = calculator.Calculate(dataset);
        var assessment = processor.Evaluate(analytics);
        return (analytics, assessment);
    }

    public async Task<StructuredAIInsightsResult?> TryGetCachedInsightsAsync(
        AssessmentScope scope,
        StudentAnalyticalProfile analytics,
        StudentAssessmentProfileV2 assessment,
        AIInsightScope insightScope,
        string? targetRef = null,
        CancellationToken ct = default)
    {
        var request = aiProjector.BuildRequest(assessment, analytics, insightScope, targetRef);
        var inputHash = aiProjector.ComputeCanonicalHash(request);
        var cached = await insightCache.TryGetAsync(
            scope, insightScope, targetRef, inputHash, request.GenerationConfigVersion, ct);
        if (cached is null)
        {
            return null;
        }

        return cached with { InputHash = inputHash, Status = NormalizeCachedStatus(cached.Status) };
    }

    public async Task<StructuredAIInsightsResult> GenerateInsightsAsync(
        AssessmentScope scope,
        AIInsightScope insightScope,
        string? targetRef,
        bool force = false,
        CancellationToken ct = default)
    {
        var (analytics, assessment, _) = await EvaluateAsync(scope, ct);
        return await GenerateInsightsAsync(scope, analytics, assessment, insightScope, targetRef, force, ct);
    }

    public async Task<StructuredAIInsightsResult> GenerateInsightsAsync(
        AssessmentScope scope,
        StudentAnalyticalProfile analytics,
        StudentAssessmentProfileV2 assessment,
        AIInsightScope insightScope,
        string? targetRef,
        bool force = false,
        CancellationToken ct = default)
    {
        var request = aiProjector.BuildRequest(assessment, analytics, insightScope, targetRef);
        var inputHash = aiProjector.ComputeCanonicalHash(request);

        if (!force)
        {
            var cached = await insightCache.TryGetAsync(
                scope, insightScope, targetRef, inputHash, request.GenerationConfigVersion, ct);
            if (cached is not null)
            {
                logger.LogInformation(
                    "Insight cache hit scope={Scope} hash={Hash}",
                    insightScope, inputHash[..Math.Min(8, inputHash.Length)]);
                return cached with
                {
                    InputHash = inputHash,
                    Status = NormalizeCachedStatus(cached.Status)
                };
            }

            var flightKey =
                $"{scope.StudentId:N}|{scope.ClassId:N}|{insightScope}|{targetRef}|{inputHash}|{request.GenerationConfigVersion}";

            var flight = InFlight.GetOrAdd(
                flightKey,
                _ => GenerateAndCacheAsync(
                    scope, analytics, assessment, insightScope, targetRef, request, inputHash, force: false, ct));

            try
            {
                return await flight.WaitAsync(ct);
            }
            finally
            {
                InFlight.TryRemove(new KeyValuePair<string, Task<StructuredAIInsightsResult>>(flightKey, flight));
            }
        }

        return await GenerateAndCacheAsync(
            scope, analytics, assessment, insightScope, targetRef, request, inputHash, force: true, ct);
    }

    private async Task<StructuredAIInsightsResult> GenerateAndCacheAsync(
        AssessmentScope scope,
        StudentAnalyticalProfile analytics,
        StudentAssessmentProfileV2 assessment,
        AIInsightScope insightScope,
        string? targetRef,
        ScopedInsightRequest request,
        string inputHash,
        bool force,
        CancellationToken ct)
    {
        // Recheck cache before calling AI (another flight may have finished).
        if (!force)
        {
            var raced = await insightCache.TryGetAsync(
                scope, insightScope, targetRef, inputHash, request.GenerationConfigVersion, ct);
            if (raced is not null)
            {
                return raced with
                {
                    InputHash = inputHash,
                    Status = NormalizeCachedStatus(raced.Status)
                };
            }
        }

        logger.LogInformation(
            "Generating AI insights scope={Scope} targetRef={TargetRef} hash={Hash} force={Force}",
            insightScope, targetRef, inputHash[..Math.Min(8, inputHash.Length)], force);

        var aliasMapper = new AiWireAliasMapper();
        var (wireRequest, aliasMap) = aliasMapper.Pack(request);
        var teacherId = aiCredits is null || classes is null
            ? (Guid?)null
            : (await classes.GetByIdAsync(scope.ClassId, ct))?.TeacherId;
        var result = teacherId is null
            ? await aiClient.GenerateInsightsAsync(wireRequest, ct)
            : await aiCredits!.RunAsync(teacherId.Value, TuteClass.Application.Services.AiCredits.AiFeatures.StudentInsights, 0,
                token => aiClient.GenerateInsightsAsync(wireRequest, token), ct);
        result = aliasMapper.Resolve(result, aliasMap);

        // Persist under BE lookup key (already includes model when InsightModelId is set).
        result = result with
        {
            InputHash = inputHash,
            GeneratedAt = result.GeneratedAt ?? DateTime.UtcNow,
            GenerationConfigVersion = request.GenerationConfigVersion
        };

        // Recheck fingerprint before persist (stale race).
        var recheck = aiProjector.ComputeCanonicalHash(
            aiProjector.BuildRequest(assessment, analytics, insightScope, targetRef));
        if (!string.Equals(recheck, inputHash, StringComparison.Ordinal))
        {
            logger.LogWarning("Insight snapshot changed during generation; marking STALE");
            return result with { Status = AIInsightStatus.STALE };
        }

        if (result.Status is AIInsightStatus.READY
            or AIInsightStatus.INSUFFICIENT_DATA
            or AIInsightStatus.INSUFFICIENT_EVIDENCE
            or AIInsightStatus.SAFE_FALLBACK)
        {
            await insightCache.SaveAsync(scope, result, inputHash, ct);
        }

        return result;
    }

    /// <summary>
    /// Cache hits stay usable; preserve terminal statuses for FE (SAFE_FALLBACK / INSUFFICIENT_DATA).
    /// Legacy READY rows and GENERATING leftovers normalize to READY.
    /// </summary>
    private static AIInsightStatus NormalizeCachedStatus(AIInsightStatus status) =>
        status switch
        {
            AIInsightStatus.SAFE_FALLBACK => AIInsightStatus.SAFE_FALLBACK,
            AIInsightStatus.INSUFFICIENT_DATA => AIInsightStatus.INSUFFICIENT_DATA,
            AIInsightStatus.INSUFFICIENT_EVIDENCE => AIInsightStatus.INSUFFICIENT_DATA,
            AIInsightStatus.STALE => AIInsightStatus.STALE,
            AIInsightStatus.FAILED => AIInsightStatus.FAILED,
            _ => AIInsightStatus.READY
        };
}
