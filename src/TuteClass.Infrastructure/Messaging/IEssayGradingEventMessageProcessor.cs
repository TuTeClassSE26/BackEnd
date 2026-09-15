namespace TuteClass.Infrastructure.Messaging;

public interface IEssayGradingEventMessageProcessor
{
    Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken = default);
}
