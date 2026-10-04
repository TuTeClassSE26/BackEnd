namespace TuteClass.Application.Common.Interfaces;

public interface INotificationRealtimePublisher
{
    Task PublishInboxChangedAsync(Guid userId, Guid eventId, CancellationToken cancellationToken = default);

    Task PublishEssayGradingChangedAsync(object payload, CancellationToken cancellationToken = default);

    Task PublishRubricBatchCompletedAsync(object payload, CancellationToken cancellationToken = default);
}
