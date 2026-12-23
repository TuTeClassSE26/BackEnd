using System.Text.Json;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

/// <summary>Stages → sessions → activities of a saved template. No ids, dates or student progress.</summary>
public sealed record TemplateSnapshot(IReadOnlyList<TemplateStage> Stages);

public sealed record TemplateStage(
    int OrderIndex,
    Guid? CurriculumNodeId,
    string Title,
    string? ChapterName,
    string Strategy,
    IReadOnlyList<TemplateSession> Sessions);

public sealed record TemplateSession(int OrderIndex, int Minutes, string Title, string? Goal, IReadOnlyList<TemplateActivity> Activities);

public sealed record TemplateActivity(
    int OrderIndex,
    string Kind,
    string Title,
    string? Instructions,
    CognitiveLevel? TargetLevel,
    int EstimatedMinutes,
    int RequestedItemCount,
    int MissingItemCount,
    decimal PassThresholdPercent,
    int MaxAttempts,
    int HintsAllowed,
    bool CanTestOut,
    bool IsChallenge,
    int XpReward,
    string ContentJson,
    string ContentSource);

/// <summary>Pure conversion between a path and its template snapshot (unit tested).</summary>
public static class LearningPathTemplates
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static TemplateSnapshot Snapshot(LearningPath path) =>
        new(path.Stages
            .Where(s => !s.IsDeleted)
            .OrderBy(s => s.OrderIndex)
            .Select(stage => new TemplateStage(
                stage.OrderIndex, stage.CurriculumNodeId, stage.Title, stage.ChapterName, stage.Strategy,
                stage.Sessions
                    .Where(x => !x.IsDeleted)
                    .OrderBy(x => x.OrderIndex)
                    .Select(session => new TemplateSession(
                        session.OrderIndex, session.Minutes, session.Title, session.Goal,
                        session.Activities
                            .Where(a => !a.IsDeleted)
                            .OrderBy(a => a.OrderIndex)
                            .Select(a => new TemplateActivity(
                                a.OrderIndex, a.Kind, a.Title, a.Instructions, a.TargetLevel, a.EstimatedMinutes,
                                a.RequestedItemCount, a.MissingItemCount, a.PassThresholdPercent, a.MaxAttempts,
                                a.HintsAllowed, a.CanTestOut, a.IsChallenge, a.XpReward, a.ContentJson, a.ContentSource))
                            .ToList()))
                    .ToList()))
            .ToList());

    private static Guid StableId(Guid templateId, string key) =>
        new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"{templateId:N}:{key}")));

    public static string Serialize(TemplateSnapshot snapshot) => JsonSerializer.Serialize(snapshot, Json);

    public static TemplateSnapshot Deserialize(string json) =>
        JsonSerializer.Deserialize<TemplateSnapshot>(json, Json) ?? new TemplateSnapshot([]);

    /// <summary>
    /// Builds the stages of a fresh path from the snapshot: new ids, every session on the next free dates (from
    /// <paramref name="startDate"/> on <paramref name="weekdays"/>), no progress (all activities locked).
    /// </summary>
    /// <param name="stableIdsOf">
    /// Template id: stages, sessions and activities get ids derived from it and their position, so the same template
    /// always yields the same ids (the popup edits activities by id). Null = fresh random ids (a real new path).
    /// </param>
    public static void BuildTree(
        LearningPath path, TemplateSnapshot snapshot, DateOnly startDate, IReadOnlyList<int> weekdays, Guid? stableIdsOf = null)
    {
        var sessionCount = snapshot.Stages.Sum(s => s.Sessions.Count);
        var dates = Planning.LearningPathPlanner.ScheduleDates(startDate, weekdays, sessionCount);
        var next = 0;
        foreach (var plannedStage in snapshot.Stages.OrderBy(s => s.OrderIndex))
        {
            var stage = new LearningPathStage
            {
                LearningPathId = path.LearningPathId,
                OrderIndex = plannedStage.OrderIndex,
                CurriculumNodeId = plannedStage.CurriculumNodeId,
                Title = plannedStage.Title,
                ChapterName = plannedStage.ChapterName,
                Strategy = plannedStage.Strategy,
                StrategyReason = "Từ lộ trình mẫu"
            };
            if (stableIdsOf is { } templateId)
                stage.StageId = StableId(templateId, $"stage:{plannedStage.OrderIndex}");
            foreach (var plannedSession in plannedStage.Sessions.OrderBy(x => x.OrderIndex))
            {
                var date = dates[next++];
                var session = new LearningPathSession
                {
                    StageId = stage.StageId,
                    OrderIndex = plannedSession.OrderIndex,
                    WeekIndex = (date.DayNumber - startDate.DayNumber) / 7 + 1,
                    ScheduledDate = date,
                    Minutes = plannedSession.Minutes,
                    Title = plannedSession.Title,
                    Goal = plannedSession.Goal
                };
                if (stableIdsOf is { } templateId2)
                    session.SessionId = StableId(templateId2, $"session:{plannedSession.OrderIndex}");
                session.StageId = stage.StageId;
                foreach (var a in plannedSession.Activities.OrderBy(x => x.OrderIndex))
                {
                    session.Activities.Add(new LearningPathActivity
                    {
                        SessionId = session.SessionId,
                        LearningPathId = path.LearningPathId,
                        OrderIndex = a.OrderIndex,
                        Kind = a.Kind,
                        Title = a.Title,
                        Instructions = a.Instructions,
                        TargetLevel = a.TargetLevel,
                        EstimatedMinutes = a.EstimatedMinutes,
                        RequestedItemCount = a.RequestedItemCount,
                        MissingItemCount = a.MissingItemCount,
                        PassThresholdPercent = a.PassThresholdPercent,
                        MaxAttempts = a.MaxAttempts,
                        HintsAllowed = a.HintsAllowed,
                        CanTestOut = a.CanTestOut,
                        IsChallenge = a.IsChallenge,
                        XpReward = a.XpReward,
                        ContentJson = a.ContentJson,
                        ContentSource = a.ContentSource,
                        Status = LearningActivityStatuses.Locked
                    });
                    if (stableIdsOf is { } templateId3)
                        session.Activities.Last().ActivityId = StableId(templateId3, $"activity:{a.OrderIndex}");
                }

                stage.Sessions.Add(session);
            }

            path.Stages.Add(stage);
        }

        Planning.LearningPathAdaptation.Renumber(path);
    }
}
