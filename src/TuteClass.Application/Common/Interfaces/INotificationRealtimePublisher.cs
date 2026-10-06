namespace TuteClass.Application.Common.Interfaces;

public interface INotificationRealtimePublisher
{
    Task PublishTuitionChangedAsync(Guid userId, Guid classId, CancellationToken cancellationToken = default);

    Task PublishInboxChangedAsync(Guid userId, Guid eventId, CancellationToken cancellationToken = default);

    Task PublishEssayGradingChangedAsync(object payload, CancellationToken cancellationToken = default);

    Task PublishRubricBatchCompletedAsync(object payload, CancellationToken cancellationToken = default);
}
