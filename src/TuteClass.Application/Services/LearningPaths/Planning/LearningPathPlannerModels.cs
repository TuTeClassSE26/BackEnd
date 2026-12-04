using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Planning;

public sealed record PlannerKnowledge(Guid NodeId, string Name, string? Requirement);

/// <summary>A curriculum node of type Lesson with its Knowledge children, in curriculum order.</summary>
public sealed record PlannerLesson(
    Guid LessonNodeId,
    string Name,
    string? ChapterName,
    IReadOnlyList<PlannerKnowledge> Knowledge);

/// <summary>Score tally over graded, attempted, tag-confirmed questions (blank answers excluded, like the calculator).</summary>
public sealed record LevelTally(int Count, decimal Earned, decimal Max)
{
    public static readonly LevelTally Empty = new(0, 0m, 0m);

    public decimal? Percent => Max > 0 ? Math.Round(Earned / Max * 100m, 2) : null;

    public LevelTally Add(decimal earned, decimal max) => new(Count + 1, Earned + earned, Max + max);
}

public sealed record LessonMastery(
    Guid LessonNodeId,
    LevelTally Overall,
    IReadOnlyDictionary<CognitiveLevel, LevelTally> ByLevel)
{
    public LevelTally Level(CognitiveLevel level) =>
        ByLevel.TryGetValue(level, out var tally) ? tally : LevelTally.Empty;
}

public sealed record PlannerInput(
    IReadOnlyList<PlannerLesson> Lessons,
    IReadOnlyDictionary<Guid, LessonMastery> Mastery,
    decimal? AverageScoreOn10,
    int GradedAssignmentCount,
    string Goal,
    DateOnly StartDate,
    int Weeks,
    IReadOnlyList<int> Weekdays,
    int SessionMinutes,
    bool IncludePreTest = false);

public sealed record LessonClassification(string Strategy, string Reason, decimal? Percent, int QuestionCount);

/// <summary>Planner output for one activity. <see cref="LevelCounts"/> is filled for question-based activities.</summary>
public sealed record PlannedActivity(
    string Kind,
    string Title,
    string Instructions,
    CognitiveLevel? Level,
    int Minutes,
    int ItemCount,
    IReadOnlyDictionary<CognitiveLevel, int> LevelCounts,
    decimal PassThresholdPercent,
    int MaxAttempts,
    int HintsAllowed,
    bool CanTestOut,
    int XpReward,
    bool IsChallenge = false);

public sealed record PlannedSession(
    int OrderIndex,
    int WeekIndex,
    DateOnly Date,
    int Minutes,
    string Title,
    string Goal,
    IReadOnlyList<PlannedActivity> Activities);

public sealed record PlannedStage(
    int OrderIndex,
    PlannerLesson? Lesson,
    string Title,
    string? ChapterName,
    string Strategy,
    decimal? BaselinePercent,
    int BaselineQuestionCount,
    string Reason,
    IReadOnlyList<PlannedSession> Sessions);

public sealed record PlannedPath(
    string LearnerTier,
    string Rationale,
    IReadOnlyList<PlannedStage> Stages,
    bool HasPreTest = false,
    bool AdvancedTests = false);

/// <summary>Knobs per strategy. This table is the "recipe" that makes weak / average / strong paths differ.</summary>
public sealed record StrategyProfile(
    string Strategy,
    int SessionWeight,
    decimal PassThresholdPercent,
    int MaxAttempts,
    int HintsAllowed,
    int FlashcardsPerKnowledge,
    IReadOnlyDictionary<CognitiveLevel, int> CheckpointMixPercent);
