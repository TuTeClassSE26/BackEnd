using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Time;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// Monthly AI review refresh for every active student of every active class.
/// A student is refreshed when their latest saved review is older than one month (or missing)
/// and their data changed since then; unchanged students cost no AI credits.
/// </summary>
public sealed class StudentInsightMonthlyRefreshService(
    IAnalyticsRepository analyticsRepository,
    StudentAssessmentServiceV2 assessmentV2,
    ILogger<StudentInsightMonthlyRefreshService> logger)
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromDays(30);

    /// <returns>Number of students whose review was regenerated.</returns>
    public async Task<int> RefreshDueAsync(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var targets = await analyticsRepository.GetInsightRefreshTargetsAsync(null, cancellationToken);
        var refreshed = 0;
        foreach (var target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (await RefreshOneAsync(target, utcNow, cancellationToken))
                {
                    refreshed++;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // e.g. teacher out of AI credits or AI service down: try again on the next run.
                logger.LogWarning(ex,
                    "Monthly AI review refresh failed class={ClassId} student={StudentId}",
                    target.ClassId, target.StudentId);
            }
        }

        return refreshed;
    }

    private async Task<bool> RefreshOneAsync(
        InsightRefreshTarget target, DateTime utcNow, CancellationToken cancellationToken)
    {
        var scope = BuildScope(target, utcNow);
        var latest = await assessmentV2.TryGetLatestInsightsAsync(
            scope, AIInsightScope.OVERVIEW, cancellationToken);
        if (latest?.GeneratedAt is DateTime generatedAt && utcNow - generatedAt < RefreshInterval)
        {
            return false;
        }

        var (analytics, assessment, _) = await assessmentV2.EvaluateAsync(scope, cancellationToken);
        if (analytics.ScoreSeries.Count == 0)
        {
            return false;
        }

        var result = await assessmentV2.ReviewAsync(scope, analytics, assessment, cancellationToken);
        return result.Changed;
    }

    /// <summary>
    /// Class-wide check (no AI call): how many active students would get a new review because their
    /// data changed or they have none yet. Students without graded work are counted separately.
    /// </summary>
    public async Task<ClassReviewPreview> PreviewClassAsync(
        Guid classId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var targets = await analyticsRepository.GetInsightRefreshTargetsAsync(classId, cancellationToken);
        var changed = new List<Guid>();
        var noData = 0;
        foreach (var target in targets)
        {
            var scope = BuildScope(target, utcNow);
            var (analytics, assessment, _) = await assessmentV2.EvaluateAsync(scope, cancellationToken);
            if (analytics.ScoreSeries.Count == 0)
            {
                noData++;
                continue;
            }

            if (await assessmentV2.NeedsReviewAsync(scope, analytics, assessment, cancellationToken))
            {
                changed.Add(target.StudentId);
            }
        }

        return new ClassReviewPreview(targets.Count, changed, noData);
    }

    /// <summary>Runs the "Nhận xét" action for the given students of a class (background job).</summary>
    /// <returns>Number of students whose review was regenerated.</returns>
    public async Task<int> ReviewClassAsync(
        Guid classId, IReadOnlyCollection<Guid> studentIds, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var targets = (await analyticsRepository.GetInsightRefreshTargetsAsync(classId, cancellationToken))
            .Where(t => studentIds.Contains(t.StudentId))
            .ToList();
        var refreshed = 0;
        foreach (var target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var scope = BuildScope(target, utcNow);
                var (analytics, assessment, _) = await assessmentV2.EvaluateAsync(scope, cancellationToken);
                if (analytics.ScoreSeries.Count == 0)
                {
                    continue;
                }

                var result = await assessmentV2.ReviewAsync(scope, analytics, assessment, cancellationToken);
                if (result.Changed)
                {
                    refreshed++;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "Class AI review failed class={ClassId} student={StudentId}",
                    target.ClassId, target.StudentId);
            }
        }

        return refreshed;
    }

    /// <summary>Same range the teacher popup uses: join date .. today (Vietnam dates).</summary>
    internal static AssessmentScope BuildScope(InsightRefreshTarget target, DateTime utcNow)
    {
        var fromDate = VietnamDateTime.ToLocalDateTime(target.JoinedAt).ToString("yyyy-MM-dd");
        var toDate = VietnamDateTime.ToLocalDateTime(utcNow).ToString("yyyy-MM-dd");
        var (fromUtc, toExclusive) = StudentAssessmentMapping.ParseDateRange(fromDate, toDate);
        return new AssessmentScope(target.ClassId, target.StudentId, target.SubjectId, fromUtc, toExclusive);
    }
}
