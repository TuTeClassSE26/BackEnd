using System.Text.Json;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

/// <summary>
/// Durable record of a class batch-grading job (stored as a non-dispatched outbox row). Progress is derived from
/// the ProcessedEvent rows each submission's terminal event writes, so the status survives API restarts and is the
/// same on every instance, unlike the process-local <see cref="EssayBatchJobTracker"/>.
/// </summary>
public sealed record EssayBatchJobSnapshot(Guid AssignmentId, DateTime StartedAt, IReadOnlyList<EssayBatchJobSnapshot.Item> Attempts)
{
    public const string OutboxEventType = "EssayBatchGradingSnapshot";

    public const string CompletedEventType = "SUBMISSION_GRADING_COMPLETED";
    public const string PartialEventType = "SUBMISSION_GRADING_PARTIAL";
    public const string FailedEventType = "SUBMISSION_GRADING_FAILED";
    public const string SupersededEventType = "SUBMISSION_GRADING_SUPERSEDED";

    /// <summary>A job not finished after this long is reported failed (results arriving later still count).</summary>
    public static readonly TimeSpan StallTimeout = TimeSpan.FromHours(2);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public sealed record Item(Guid AttemptId, Guid JobId, IReadOnlyList<Guid> QuestionIds);

    public OutboxMessage ToOutbox(Guid trackingJobId) => new()
    {
        Id = Guid.NewGuid(),
        EventType = OutboxEventType,
        AggregateId = trackingJobId.ToString(),
        Payload = JsonSerializer.Serialize(this, JsonOptions),
        // Bookkeeping only: never dispatched to the broker.
        Status = OutboxMessageStatus.Published,
        CreatedAt = StartedAt
    };

    public static EssayBatchJobSnapshot? Parse(OutboxMessage? message)
    {
        if (message is null) return null;
        try { return JsonSerializer.Deserialize<EssayBatchJobSnapshot>(message.Payload, JsonOptions); }
        catch (JsonException) { return null; }
    }

    public BatchGradeJobStatusDto ComputeStatus(Guid trackingJobId, IEnumerable<ProcessedEvent> events, DateTime now)
    {
        var outcomes = events
            .GroupBy(e => e.JobId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.ProcessedAt).ToList());
        int succeeded = 0, partial = 0, failed = 0;
        DateTime? lastAt = null;
        foreach (var attempt in Attempts)
        {
            if (!outcomes.TryGetValue(attempt.JobId, out var list)) continue;
            var terminal = list.FirstOrDefault(e => e.EventType is CompletedEventType or PartialEventType
                or FailedEventType or SupersededEventType);
            if (terminal is null) continue;
            if (lastAt is null || terminal.ProcessedAt > lastAt) lastAt = terminal.ProcessedAt;
            switch (terminal.EventType)
            {
                case PartialEventType: partial++; break;
                case FailedEventType: failed++; break;
                default: succeeded++; break;
            }
        }

        var total = Attempts.Count;
        var finished = succeeded + partial + failed;
        var done = finished >= total;
        var stalled = !done && now - StartedAt > StallTimeout;
        // One student's failure must not fail the class: the job fails only when nothing at all was graded.
        var status = done
            ? (failed == total && total > 0 ? "FAILED" : "COMPLETED")
            : stalled ? "FAILED" : "PROCESSING";
        return new BatchGradeJobStatusDto(trackingJobId, AssignmentId, status,
            CompletedCount: succeeded + partial,
            TotalCount: total,
            ProgressPercentage: total == 0 ? 100 : (int)(100m * finished / total),
            StartedAt: StartedAt,
            CompletedAt: done ? lastAt ?? now : stalled ? now : null,
            FailedCount: partial + failed);
    }
}
