using TuteClass.Application.Services.Assignments;
namespace TuteClass.Application.UnitTests.Services.Assignments;
public sealed class EssayBatchJobTrackerTests
{
    [Fact]
    public void Progress_RequiresCurrentJobAndEveryExpectedQuestion()
    {
        var id = Guid.NewGuid(); var attempt = Guid.NewGuid(); var other = Guid.NewGuid();
        var q1 = Guid.NewGuid(); var q2 = Guid.NewGuid();
        EssayBatchJobTracker.Register(id, Guid.NewGuid(), new() { [attempt] = [q1, q2], [other] = [q1] });
        EssayBatchJobTracker.Record(Guid.NewGuid(), attempt, [q1, q2]);
        Assert.Equal(0, EssayBatchJobTracker.Get(id)!.CompletedCount);
        EssayBatchJobTracker.Record(id, attempt, [q1]);
        Assert.Equal(0, EssayBatchJobTracker.Get(id)!.CompletedCount);
        EssayBatchJobTracker.Record(id, attempt, [q2]);
        Assert.Equal("PROCESSING", EssayBatchJobTracker.Get(id)!.Status);
        Assert.Equal(1, EssayBatchJobTracker.Get(id)!.CompletedCount);
        EssayBatchJobTracker.Record(id, other, [q1]);
        Assert.Equal("COMPLETED", EssayBatchJobTracker.Get(id)!.Status);
        EssayBatchJobTracker.Record(id, other, [], failed: true);
        Assert.Equal("COMPLETED", EssayBatchJobTracker.Get(id)!.Status);
    }
    [Fact]
    public void OneFailure_ContinuesTrackingOthers_ThenCompletesWithFailedCount()
    {
        var id = Guid.NewGuid(); var attempt = Guid.NewGuid(); var other = Guid.NewGuid(); var q = Guid.NewGuid();
        EssayBatchJobTracker.Register(id, Guid.NewGuid(), new() { [attempt] = [q], [other] = [q] });
        EssayBatchJobTracker.Record(id, attempt, [], failed: true);
        Assert.Equal("PROCESSING", EssayBatchJobTracker.Get(id)!.Status);
        EssayBatchJobTracker.Record(id, other, [q]);
        var status = EssayBatchJobTracker.Get(id)!;
        // One student's failure does not fail the class.
        Assert.Equal("COMPLETED", status.Status);
        Assert.Equal(1, status.CompletedCount);
        Assert.Equal(1, status.FailedCount);
    }

    [Fact]
    public void EveryFailure_EndsFailed()
    {
        var id = Guid.NewGuid(); var attempt = Guid.NewGuid(); var other = Guid.NewGuid(); var q = Guid.NewGuid();
        EssayBatchJobTracker.Register(id, Guid.NewGuid(), new() { [attempt] = [q], [other] = [q] });
        EssayBatchJobTracker.Record(id, attempt, [], failed: true);
        EssayBatchJobTracker.Record(id, other, [], failed: true);
        Assert.Equal("FAILED", EssayBatchJobTracker.Get(id)!.Status);
        Assert.Equal(0, EssayBatchJobTracker.Get(id)!.CompletedCount);
    }

    [Fact]
    public void PartialSubmission_CountsAsCompletedWithFailure()
    {
        var id = Guid.NewGuid(); var attempt = Guid.NewGuid(); var q1 = Guid.NewGuid(); var q2 = Guid.NewGuid();
        EssayBatchJobTracker.Register(id, Guid.NewGuid(), new() { [attempt] = [q1, q2] });
        EssayBatchJobTracker.Record(id, attempt, [q1], failed: true);
        var status = EssayBatchJobTracker.Get(id)!;
        Assert.Equal("COMPLETED", status.Status);
        Assert.Equal(1, status.CompletedCount);
        Assert.Equal(1, status.FailedCount);
    }
    [Fact]
    public void EmptyBatch_IsCompleteWithZeroTotal()
    {
        var id = Guid.NewGuid(); EssayBatchJobTracker.Register(id, Guid.NewGuid(), []);
        var result = EssayBatchJobTracker.Get(id)!;
        Assert.Equal(0, result.TotalCount); Assert.Equal(100, result.ProgressPercentage);
        Assert.Equal("COMPLETED", result.Status);
    }

    [Fact]
    public void ChildJobs_AggregateIntoOperationWithoutCrossSubmissionCompletion()
    {
        var operation = Guid.NewGuid(); var child = Guid.NewGuid(); var attempt = Guid.NewGuid(); var q = Guid.NewGuid();
        EssayBatchJobTracker.Register(operation, Guid.NewGuid(), new() { [attempt] = [q] }, new() { [child] = attempt });
        EssayBatchJobTracker.Record(child, Guid.NewGuid(), [q]);
        Assert.Equal(0, EssayBatchJobTracker.Get(operation)!.CompletedCount);
        EssayBatchJobTracker.Record(child, attempt, [q]);
        Assert.Equal(operation, EssayBatchJobTracker.ResolveOperationId(child));
        Assert.Equal("COMPLETED", EssayBatchJobTracker.Get(operation)!.Status);
    }
}
