using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.UnitTests.Services.Analytics;

/// <summary>Single "Nhận xét" button: only regenerate when the student's data changed.</summary>
public sealed class StudentReviewTests
{
    private readonly AiInputProjector _projector = new();
    private readonly Mock<IScopedInsightAiClient> _ai = new();
    private readonly Mock<IStudentAssessmentInsightCache> _cache = new();

    [Fact]
    public void Fingerprint_IgnoresToDate_SoItDoesNotChangeEveryDay()
    {
        var (assessment, analytics) = Build(new DateTime(2026, 12, 6, 17, 0, 0, DateTimeKind.Utc));
        var (nextDayAssessment, nextDayAnalytics) = Build(new DateTime(2026, 12, 7, 17, 0, 0, DateTimeKind.Utc));

        var today = _projector.ComputeCanonicalHash(
            _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW));
        var tomorrow = _projector.ComputeCanonicalHash(
            _projector.BuildRequest(nextDayAssessment, nextDayAnalytics, AIInsightScope.OVERVIEW));

        Assert.Equal(today, tomorrow);
    }

    [Fact]
    public async Task Review_NoNewData_ReturnsSavedReviewWithoutCallingAi()
    {
        var (assessment, analytics) = Build(null);
        SetupLatest(AIInsightScope.OVERVIEW, Hash(assessment, analytics, AIInsightScope.OVERVIEW));
        SetupLatest(AIInsightScope.HIGHLIGHTS, Hash(assessment, analytics, AIInsightScope.HIGHLIGHTS));

        var result = await CreateService().ReviewAsync(assessment.Scope, analytics, assessment);

        Assert.False(result.Changed);
        Assert.NotNull(result.Overview);
        Assert.NotNull(result.Highlights);
        _ai.Verify(a => a.GenerateInsightsAsync(It.IsAny<ScopedInsightRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Review_OverviewDataChanged_RegeneratesOnlyOverviewAndSavesUnderRequestedScope()
    {
        var (assessment, analytics) = Build(null);
        SetupLatest(AIInsightScope.OVERVIEW, "old-fingerprint");
        SetupLatest(AIInsightScope.HIGHLIGHTS, Hash(assessment, analytics, AIInsightScope.HIGHLIGHTS));
        // AI echoes a wrong scope: the row must still be saved as OVERVIEW.
        _ai.Setup(a => a.GenerateInsightsAsync(It.IsAny<ScopedInsightRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result(AIInsightScope.HIGHLIGHTS, "ai"));

        var result = await CreateService().ReviewAsync(assessment.Scope, analytics, assessment);

        Assert.True(result.Changed);
        Assert.Equal(AIInsightScope.OVERVIEW, result.Overview!.Scope);
        _ai.Verify(a => a.GenerateInsightsAsync(
                It.Is<ScopedInsightRequest>(r => r.Scope == AIInsightScope.OVERVIEW), It.IsAny<CancellationToken>()),
            Times.Once);
        _ai.Verify(a => a.GenerateInsightsAsync(
                It.Is<ScopedInsightRequest>(r => r.Scope == AIInsightScope.HIGHLIGHTS), It.IsAny<CancellationToken>()),
            Times.Never);
        _cache.Verify(c => c.SaveAsync(
                assessment.Scope,
                It.Is<StructuredAIInsightsResult>(r => r.Scope == AIInsightScope.OVERVIEW),
                Hash(assessment, analytics, AIInsightScope.OVERVIEW),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task NeedsReview_FalseWhenSavedMatches_TrueWhenMissing()
    {
        var (assessment, analytics) = Build(null);
        var service = CreateService();
        Assert.True(await service.NeedsReviewAsync(assessment.Scope, analytics, assessment));

        SetupLatest(AIInsightScope.OVERVIEW, Hash(assessment, analytics, AIInsightScope.OVERVIEW));
        SetupLatest(AIInsightScope.HIGHLIGHTS, Hash(assessment, analytics, AIInsightScope.HIGHLIGHTS));
        Assert.False(await service.NeedsReviewAsync(assessment.Scope, analytics, assessment));
        _ai.Verify(a => a.GenerateInsightsAsync(It.IsAny<ScopedInsightRequest>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Review_NoSavedReview_GeneratesBoth()
    {
        var (assessment, analytics) = Build(null);
        _ai.Setup(a => a.GenerateInsightsAsync(It.IsAny<ScopedInsightRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ScopedInsightRequest r, CancellationToken _) => Result(r.Scope, "ai"));

        var result = await CreateService().ReviewAsync(assessment.Scope, analytics, assessment);

        Assert.True(result.Changed);
        Assert.Equal(AIInsightScope.OVERVIEW, result.Overview!.Scope);
        Assert.Equal(AIInsightScope.HIGHLIGHTS, result.Highlights!.Scope);
    }

    private StudentAssessmentServiceV2 CreateService() => new(
        new AssessmentDataNormalizer(),
        new StudentAnalyticsCalculator(),
        new StudentAssessmentProcessor(),
        _projector,
        Mock.Of<IAssessmentRawDataLoader>(),
        _ai.Object,
        _cache.Object,
        NullLogger<StudentAssessmentServiceV2>.Instance);

    private void SetupLatest(AIInsightScope scope, string fingerprint) =>
        _cache.Setup(c => c.TryGetLatestAsync(It.IsAny<AssessmentScope>(), scope, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result(scope, fingerprint));

    private string Hash(StudentAssessmentProfileV2 assessment, StudentAnalyticalProfile analytics, AIInsightScope scope) =>
        _projector.ComputeCanonicalHash(_projector.BuildRequest(assessment, analytics, scope));

    private static StructuredAIInsightsResult Result(AIInsightScope scope, string hash) => new(
        scope, null, AIInsightStatus.READY, hash, DateTime.UtcNow, "2.7", "1.0", "3.7", [], null);

    private static readonly Guid ClassId = Guid.NewGuid();
    private static readonly Guid StudentId = Guid.NewGuid();
    private static readonly Guid SubjectId = Guid.NewGuid();

    private static (StudentAssessmentProfileV2, StudentAnalyticalProfile) Build(DateTime? toExclusive)
    {
        var scope = new AssessmentScope(ClassId, StudentId, SubjectId,
            new DateTime(2026, 9, 1, 17, 0, 0, DateTimeKind.Utc), toExclusive);
        var item = new AssessmentItem(
            "KNOWLEDGE:K1", AssessmentDimension.KNOWLEDGE, "K1",
            AssessmentStatus.EVALUATED, MasteryLabel.NEEDS_IMPROVEMENT,
            null, null, 0.3, 3, "K1: Cần cải thiện",
            ["Q:1:A:1"], ["ACHIEVEMENT_RATE:30%"], []);
        var assessment = new StudentAssessmentProfileV2(
            scope, true, ["LOW_ACADEMIC"], false,
            [item],
            [],
            [new HighlightItem(item.AssessmentId, "WEAKNESS", 1, item.ReasonCodes)],
            [new ReviewPriorityItem("K1", [item.AssessmentId], 1, "NEEDS_IMPROVEMENT")],
            "1.0");
        var analytics = new StudentAnalyticalProfile(
            scope, 4m, "Kém",
            [], [], [], [], false, null,
            new CompletionMetric(1, 1, 0, 3, 1),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            []);
        return (assessment, analytics);
    }
}
