namespace TuteClass.Application.Common.Interfaces;

/// <summary>
/// Background queue for the class-wide "Nhận xét cả lớp" button: AI reviews for a whole class can
/// take minutes, so the request only queues them.
/// </summary>
public interface IClassInsightReviewQueue
{
    /// <summary>Queues a class review. Returns false when that class is already queued or running.</summary>
    bool TryEnqueue(Guid classId, IReadOnlyCollection<Guid> studentIds);

    bool IsRunning(Guid classId);
}
