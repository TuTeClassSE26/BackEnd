namespace TuteClass.Infrastructure.Messaging;

public interface IRabbitMqPublisher
{
    Task PublishWithConfirmAsync(
        string exchange,
        string routingKey,
        string eventType,
        string payload,
        CancellationToken cancellationToken = default);
}
