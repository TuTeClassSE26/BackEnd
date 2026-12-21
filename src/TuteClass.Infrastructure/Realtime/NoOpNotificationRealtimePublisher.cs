using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Realtime;

public sealed class NoOpNotificationRealtimePublisher : INotificationRealtimePublisher
{
    public Task PublishTuitionChangedAsync(Guid userId, Guid classId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task PublishInboxChangedAsync(
        Guid userId,
        Guid eventId,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task PublishEssayGradingChangedAsync(object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task PublishRubricBatchCompletedAsync(
        object payload,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task PublishAccountLockedAsync(Guid userId, string message, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
