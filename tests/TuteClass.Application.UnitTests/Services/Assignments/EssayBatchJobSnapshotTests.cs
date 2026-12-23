using TuteClass.Application.Services.Assignments;
using TuteClass.Domain.Entities.Messaging;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class EssayBatchJobSnapshotTests
{
    private static readonly DateTime Start = new(2026, 12, 14, 8, 0, 0, DateTimeKind.Utc);

    private static (EssayBatchJobSnapshot Snapshot, Guid[] Jobs) Snapshot(int count)
    {
        var jobs = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
        return (new EssayBatchJobSnapshot(Guid.NewGuid(), Start,
            jobs.Select(job => new EssayBatchJobSnapshot.Item(Guid.NewGuid(), job, [Guid.NewGuid()])).ToList()), jobs);
    }

    private static ProcessedEvent Event(Guid job, string type, int minute = 1) =>
        new() { EventId = Guid.NewGuid().ToString(), JobId = job, EventType = type, ProcessedAt = Start.AddMinutes(minute) };

    [Fact]
    public void RoundTripsThroughOutbox_AndIsNeverDispatched()
    {
        var (snapshot, _) = Snapshot(2);
        var tracking = Guid.NewGuid();
        var message = snapshot.ToOutbox(tracking);
        Assert.Equal(TuteClass.Domain.Enums.OutboxMessageStatus.Published, message.Status);
        var parsed = EssayBatchJobSnapshot.Parse(message)!;
        Assert.Equal(snapshot.AssignmentId, parsed.AssignmentId);
        Assert.Equal(snapshot.Attempts.Select(a => a.JobId), parsed.Attempts.Select(a => a.JobId));
        Assert.Null(EssayBatchJobSnapshot.Parse(new OutboxMessage { Payload = "not json" }));
    }

    [Fact]
    public void ProgressComesFromProcessedEvents()
    {
        var (snapshot, jobs) = Snapshot(3);
        var status = snapshot.ComputeStatus(Guid.NewGuid(), [Event(jobs[0], EssayBatchJobSnapshot.CompletedEventType)], Start.AddMinutes(2));
        Assert.Equal("PROCESSING", status.Status);
        Assert.Equal(1, status.CompletedCount);
        Assert.Equal(33, status.ProgressPercentage);
        Assert.Null(status.CompletedAt);
    }

    [Fact]
    public void OneFailedStudent_DoesNotFailTheClass()
    {
        var (snapshot, jobs) = Snapshot(3);
        var status = snapshot.ComputeStatus(Guid.NewGuid(),
        [
            Event(jobs[0], EssayBatchJobSnapshot.CompletedEventType),
            Event(jobs[1], EssayBatchJobSnapshot.PartialEventType),
            Event(jobs[2], EssayBatchJobSnapshot.FailedEventType, minute: 5)
        ], Start.AddMinutes(10));
        Assert.Equal("COMPLETED", status.Status);
        Assert.Equal(2, status.CompletedCount);
        Assert.Equal(2, status.FailedCount);
        Assert.Equal(100, status.ProgressPercentage);
        Assert.Equal(Start.AddMinutes(5), status.CompletedAt);
    }

    [Fact]
    public void EveryStudentFailed_FailsTheJob()
    {
        var (snapshot, jobs) = Snapshot(2);
        var status = snapshot.ComputeStatus(Guid.NewGuid(), jobs.Select(j => Event(j, EssayBatchJobSnapshot.FailedEventType)), Start.AddMinutes(3));
        Assert.Equal("FAILED", status.Status);
    }

    [Fact]
    public void SupersededJobsCountAsFinished()
    {
        var (snapshot, jobs) = Snapshot(1);
        var status = snapshot.ComputeStatus(Guid.NewGuid(), [Event(jobs[0], EssayBatchJobSnapshot.SupersededEventType)], Start.AddMinutes(3));
        Assert.Equal("COMPLETED", status.Status);
    }

    [Fact]
    public void StalledJob_ReadsFailed_ButLateResultsStillComplete()
    {
        var (snapshot, jobs) = Snapshot(1);
        var late = Start + EssayBatchJobSnapshot.StallTimeout + TimeSpan.FromMinutes(1);
        Assert.Equal("FAILED", snapshot.ComputeStatus(Guid.NewGuid(), [], late).Status);
        Assert.Equal("COMPLETED", snapshot.ComputeStatus(Guid.NewGuid(),
            [Event(jobs[0], EssayBatchJobSnapshot.CompletedEventType, minute: 200)], late).Status);
    }
}
