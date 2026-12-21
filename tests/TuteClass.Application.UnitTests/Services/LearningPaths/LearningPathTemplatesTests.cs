using Xunit;
using FluentAssertions;
using TuteClass.Application.Services.LearningPaths;
using TuteClass.Domain.Entities.LearningPaths;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.LearningPaths;

public sealed class LearningPathTemplatesTests
{
    private static LearningPath SamplePath()
    {
        var path = new LearningPath { StudentId = Guid.NewGuid(), ClassId = Guid.NewGuid(), Title = "Lộ trình A" };
        var stage = new LearningPathStage { LearningPathId = path.LearningPathId, OrderIndex = 1, Title = "Bài 1" };
        for (var i = 1; i <= 3; i++)
        {
            var session = new LearningPathSession
            {
                StageId = stage.StageId, OrderIndex = i, ScheduledDate = new DateOnly(2026, 1, i), Minutes = 30, Title = $"Buổi {i}"
            };
            session.Activities.Add(new LearningPathActivity
            {
                SessionId = session.SessionId,
                LearningPathId = path.LearningPathId,
                OrderIndex = i,
                Kind = LearningActivityKinds.Quiz,
                Title = $"Quiz {i}",
                ContentJson = "{\"questions\":[]}",
                // Progress of the source student must not travel with the template.
                Status = LearningActivityStatuses.Completed,
                AttemptCount = 2,
                BestScorePercent = 90,
                Passed = true
            });
            stage.Sessions.Add(session);
        }

        path.Stages.Add(stage);
        return path;
    }

    [Fact]
    public void Snapshot_round_trips_through_json()
    {
        var snapshot = LearningPathTemplates.Snapshot(SamplePath());

        var back = LearningPathTemplates.Deserialize(LearningPathTemplates.Serialize(snapshot));

        back.Stages.Should().HaveCount(1);
        back.Stages[0].Sessions.Should().HaveCount(3);
        back.Stages[0].Sessions[1].Activities[0].Title.Should().Be("Quiz 2");
        back.Stages[0].Sessions[1].Activities[0].ContentJson.Should().Be("{\"questions\":[]}");
    }

    [Fact]
    public void Snapshot_skips_deleted_sessions_and_activities()
    {
        var path = SamplePath();
        path.Stages.First().Sessions.First().IsDeleted = true;
        path.Stages.First().Sessions.Last().Activities.First().IsDeleted = true;

        var snapshot = LearningPathTemplates.Snapshot(path);

        snapshot.Stages[0].Sessions.Should().HaveCount(2);
        snapshot.Stages[0].Sessions.Sum(s => s.Activities.Count).Should().Be(1);
    }

    [Fact]
    public void BuildTree_gives_new_ids_new_dates_and_no_progress()
    {
        var source = SamplePath();
        var snapshot = LearningPathTemplates.Snapshot(source);
        var target = new LearningPath { StudentId = Guid.NewGuid(), ClassId = Guid.NewGuid() };

        // Monday 2026-03-02, Wednesday and Friday.
        LearningPathTemplates.BuildTree(target, snapshot, new DateOnly(2026, 3, 2), [1, 3, 5]);

        var sessions = target.Stages.SelectMany(s => s.Sessions).OrderBy(s => s.OrderIndex).ToList();
        sessions.Select(s => s.ScheduledDate).Should().Equal(new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 4), new DateOnly(2026, 3, 6));
        sessions.Select(s => s.WeekIndex).Should().OnlyContain(w => w == 1);
        target.Stages.First().LearningPathId.Should().Be(target.LearningPathId);
        target.Stages.First().StageId.Should().NotBe(source.Stages.First().StageId);

        var activities = sessions.SelectMany(s => s.Activities).OrderBy(a => a.OrderIndex).ToList();
        activities.Select(a => a.OrderIndex).Should().Equal(1, 2, 3);
        activities.Should().OnlyContain(a =>
            a.Status == LearningActivityStatuses.Locked && a.AttemptCount == 0 && a.BestScorePercent == null
            && a.Passed == null && a.LearningPathId == target.LearningPathId);
        activities.Select(a => a.ContentJson).Should().OnlyContain(c => c == "{\"questions\":[]}");
    }

    [Fact]
    public void BuildTree_spreads_sessions_over_more_weeks_with_fewer_weekdays()
    {
        var snapshot = LearningPathTemplates.Snapshot(SamplePath());
        var target = new LearningPath();

        LearningPathTemplates.BuildTree(target, snapshot, new DateOnly(2026, 3, 2), [1]);

        target.Stages.SelectMany(s => s.Sessions).OrderBy(s => s.OrderIndex).Select(s => s.WeekIndex)
            .Should().Equal(1, 2, 3);
    }

    [Fact]
    public void BuildTree_with_a_template_id_gives_the_same_ids_every_time()
    {
        var snapshot = LearningPathTemplates.Snapshot(SamplePath());
        var templateId = Guid.NewGuid();
        var first = new LearningPath();
        var second = new LearningPath();

        LearningPathTemplates.BuildTree(first, snapshot, new DateOnly(2026, 3, 2), [1, 3, 5], templateId);
        LearningPathTemplates.BuildTree(second, snapshot, new DateOnly(2026, 4, 6), [2, 4], templateId);

        var a = first.Stages.SelectMany(s => s.Sessions).SelectMany(x => x.Activities).OrderBy(x => x.OrderIndex).Select(x => x.ActivityId).ToList();
        var b = second.Stages.SelectMany(s => s.Sessions).SelectMany(x => x.Activities).OrderBy(x => x.OrderIndex).Select(x => x.ActivityId).ToList();
        a.Should().Equal(b);
        a.Distinct().Should().HaveCount(3);
        first.Stages.SelectMany(s => s.Sessions).Should().OnlyContain(x => x.StageId == first.Stages.First().StageId);
    }

    [Fact]
    public void Edited_activities_survive_a_snapshot_round_trip()
    {
        var templateId = Guid.NewGuid();
        var path = new LearningPath();
        LearningPathTemplates.BuildTree(path, LearningPathTemplates.Snapshot(SamplePath()), new DateOnly(2026, 3, 2), [1, 3, 5], templateId);
        path.Stages.SelectMany(s => s.Sessions).SelectMany(x => x.Activities).First(a => a.OrderIndex == 2).Title = "Đã sửa";

        var back = LearningPathTemplates.Deserialize(LearningPathTemplates.Serialize(LearningPathTemplates.Snapshot(path)));

        back.Stages[0].Sessions[1].Activities[0].Title.Should().Be("Đã sửa");
        back.Stages[0].Sessions[0].Activities[0].Title.Should().Be("Quiz 1");
    }
}
