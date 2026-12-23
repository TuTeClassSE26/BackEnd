using System.Collections.Concurrent;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.Assignments;

// Process-local progress only. Durable AI suggestions remain the source of truth after restart.
public static class EssayBatchJobTracker
{
    private sealed class Job(Guid assignmentId, Dictionary<Guid, HashSet<Guid>> expected)
    {
        public readonly object Gate = new();
        public readonly Dictionary<Guid, HashSet<Guid>> Expected = expected;
        public readonly Dictionary<Guid, HashSet<Guid>> Received = new();
        public readonly HashSet<Guid> Failed = new();
        public BatchGradeJobStatusDto Status = new(Guid.Empty, assignmentId, "PROCESSING", 0, expected.Count, 0, DateTime.UtcNow, null);
    }
    private static readonly ConcurrentDictionary<Guid, Job> Jobs = new();
    private static readonly ConcurrentDictionary<Guid, (Guid OperationId, Guid AttemptId)> ChildJobs = new();

    public static Guid ResolveOperationId(Guid jobId) => ChildJobs.TryGetValue(jobId, out var child) ? child.OperationId : jobId;

    public static void Register(Guid jobId, Guid assignmentId, Dictionary<Guid, HashSet<Guid>> expected, Dictionary<Guid, Guid>? childJobs = null)
    {
        foreach (var item in Jobs.Where(p => p.Value.Status.StartedAt < DateTime.UtcNow.AddHours(-24)))
        {
            Jobs.TryRemove(item.Key, out _);
            foreach (var child in ChildJobs.Where(c => c.Value.OperationId == item.Key)) ChildJobs.TryRemove(child.Key, out _);
        }
        var job = new Job(assignmentId, expected);
        job.Status = job.Status with { JobId = jobId, Status = expected.Count == 0 ? "COMPLETED" : "PROCESSING",
            ProgressPercentage = expected.Count == 0 ? 100 : 0, CompletedAt = expected.Count == 0 ? DateTime.UtcNow : null };
        Jobs[jobId] = job;
        foreach (var child in childJobs ?? []) ChildJobs[child.Key] = (jobId, child.Value);
    }

    public static BatchGradeJobStatusDto? Get(Guid jobId)
    {
        if (!Jobs.TryGetValue(jobId, out var job)) return null;
        lock (job.Gate)
        {
            // A stalled job reads as failed, but is not locked: results that still arrive keep updating it.
            if (job.Status.CompletedAt is null && DateTime.UtcNow - job.Status.StartedAt > EssayBatchJobSnapshot.StallTimeout)
                return job.Status with { Status = "FAILED", CompletedAt = DateTime.UtcNow };
            return job.Status;
        }
    }

    public static void Record(Guid jobId, Guid attemptId, IEnumerable<Guid> questions, bool failed = false)
    {
        if (ChildJobs.TryGetValue(jobId, out var child))
        {
            if (child.AttemptId != attemptId) return;
            jobId = child.OperationId;
        }
        if (!Jobs.TryGetValue(jobId, out var job)) return;
        lock (job.Gate)
        {
            if (!job.Expected.ContainsKey(attemptId) || job.Status.CompletedAt.HasValue) return;
            if (failed) job.Failed.Add(attemptId);
            if (!job.Received.TryGetValue(attemptId, out var received)) job.Received[attemptId] = received = [];
            received.UnionWith(questions);
            var complete = job.Expected.Count(p => !job.Failed.Contains(p.Key)
                && job.Received.TryGetValue(p.Key, out var values) && p.Value.IsSubsetOf(values));
            // A submission with a failed question still finished (its other answers were graded).
            var fullyFailed = job.Failed.Count(id => !job.Received.TryGetValue(id, out var values) || values.Count == 0);
            var finished = complete + job.Failed.Count;
            var terminal = finished >= job.Expected.Count;
            job.Status = job.Status with { CompletedCount = job.Expected.Count - fullyFailed - (job.Expected.Count - finished),
                ProgressPercentage = job.Expected.Count == 0 ? 100 : (int)(100m * finished / job.Expected.Count),
                // One student's failure must not fail the class: only a job where nothing was graded fails.
                Status = terminal ? fullyFailed >= job.Expected.Count ? "FAILED" : "COMPLETED" : "PROCESSING",
                CompletedAt = terminal ? DateTime.UtcNow : null, FailedCount = job.Failed.Count };
        }
    }
}
