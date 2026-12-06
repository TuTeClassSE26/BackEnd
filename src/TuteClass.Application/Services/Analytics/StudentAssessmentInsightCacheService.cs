using System.Text.Json;
using System.Text.Json.Serialization;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Domain.Entities.Analytics;

namespace TuteClass.Application.Services.Analytics;

public sealed class StudentAssessmentInsightCacheService(
    IAnalyticsRepository analyticsRepository,
    IUnitOfWork unitOfWork) : IStudentAssessmentInsightCache
{
    private const string Timezone = "Asia/Ho_Chi_Minh";
    private const string VisibilityPolicy = "TEACHER";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<StructuredAIInsightsResult?> TryGetAsync(
        AssessmentScope scope,
        AIInsightScope insightScope,
        string? targetRef,
        string dataFingerprint,
        string generationConfigVersion,
        CancellationToken cancellationToken = default)
    {
        var row = await analyticsRepository.GetInsightCacheAsync(
            scope.StudentId,
            scope.ClassId,
            scope.SubjectId,
            scope.FromUtc,
            scope.ToUtcExclusive,
            Timezone,
            VisibilityPolicy,
            insightScope.ToString(),
            targetRef,
            dataFingerprint,
            generationConfigVersion,
            cancellationToken);

        if (row is null || string.IsNullOrWhiteSpace(row.OutputJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<StructuredAIInsightsResult>(row.OutputJson, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<StructuredAIInsightsResult?> TryGetLatestAsync(
        AssessmentScope scope,
        AIInsightScope insightScope,
        string? targetRef,
        CancellationToken cancellationToken = default)
    {
        var row = await analyticsRepository.GetLatestInsightCacheAsync(
            scope.StudentId,
            scope.ClassId,
            scope.SubjectId,
            insightScope.ToString(),
            targetRef,
            cancellationToken);

        if (row is null || string.IsNullOrWhiteSpace(row.OutputJson))
        {
            return null;
        }

        try
        {
            var result = JsonSerializer.Deserialize<StructuredAIInsightsResult>(row.OutputJson, JsonOptions);
            return result is null
                ? null
                : result with
                {
                    InputHash = row.DataFingerprint,
                    GeneratedAt = result.GeneratedAt ?? row.GeneratedAt
                };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task SaveAsync(
        AssessmentScope scope,
        StructuredAIInsightsResult result,
        string dataFingerprint,
        CancellationToken cancellationToken = default)
    {
        var existing = await analyticsRepository.GetInsightCacheAsync(
            scope.StudentId,
            scope.ClassId,
            scope.SubjectId,
            scope.FromUtc,
            scope.ToUtcExclusive,
            Timezone,
            VisibilityPolicy,
            result.Scope.ToString(),
            result.TargetRef,
            dataFingerprint,
            result.GenerationConfigVersion,
            cancellationToken);

        var json = JsonSerializer.Serialize(result, JsonOptions);
        var now = DateTime.UtcNow;

        if (existing is null)
        {
            await analyticsRepository.AddInsightCacheAsync(
                new StudentAssessmentInsightCache
                {
                    StudentId = scope.StudentId,
                    ClassId = scope.ClassId,
                    SubjectId = scope.SubjectId,
                    FromUtc = scope.FromUtc,
                    ToUtcExclusive = scope.ToUtcExclusive,
                    Timezone = Timezone,
                    VisibilityPolicy = VisibilityPolicy,
                    InsightScope = result.Scope.ToString(),
                    TargetId = result.TargetRef,
                    DataFingerprint = dataFingerprint,
                    GenerationConfigVersion = result.GenerationConfigVersion,
                    Status = result.Status.ToString(),
                    OutputJson = json,
                    GeneratedAt = result.GeneratedAt ?? now,
                    ValidatedAt = now
                },
                cancellationToken);
        }
        else
        {
            existing.Status = result.Status.ToString();
            existing.OutputJson = json;
            existing.GeneratedAt = result.GeneratedAt ?? now;
            existing.ValidatedAt = now;
            analyticsRepository.UpdateInsightCache(existing);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
