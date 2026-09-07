using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace TuteClass.Infrastructure.Messaging;

public sealed class RabbitMqPublisher(
    IRabbitMqConnection connection,
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqPublisher> logger) : IRabbitMqPublisher
{
    public Task PublishWithConfirmAsync(
        string exchange,
        string routingKey,
        string eventType,
        string payload,
        Guid messageId,
        string correlationId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        ArgumentException.ThrowIfNullOrWhiteSpace(exchange);
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        if (messageId == Guid.Empty) throw new ArgumentException("Message ID must not be empty.", nameof(messageId));
        cancellationToken.ThrowIfCancellationRequested();

        if (!connection.IsConnected)
        {
            if (!connection.TryConnect())
            {
                throw new InvalidOperationException("RabbitMQ connection is not available to publish message.");
            }
        }

        using var channel = connection.CreateModel();

        // Enable publisher confirms
        channel.ConfirmSelect();

        var wasReturned = false;
        ushort returnCode = 0;
        string? returnText = null;
        channel.BasicReturn += (_, args) =>
        {
            wasReturned = true;
            returnCode = args.ReplyCode;
            returnText = args.ReplyText;
        };

        // Ensure exchange exists
        if (!string.IsNullOrWhiteSpace(exchange))
        {
            channel.ExchangeDeclare(
                exchange: exchange,
                type: ExchangeType.Topic,
                durable: true,
                autoDelete: false,
                arguments: null);
        }

        var body = Encoding.UTF8.GetBytes(payload);
        var properties = channel.CreateBasicProperties();
        properties.Persistent = true;
        properties.ContentType = "application/json";
        properties.Type = eventType;
        properties.MessageId = messageId.ToString();
        properties.CorrelationId = correlationId;
        properties.Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        channel.BasicPublish(
            exchange: exchange,
            routingKey: routingKey,
            mandatory: true,
            basicProperties: properties,
            body: body);

        var timeout = TimeSpan.FromSeconds(options.Value.PublisherConfirmTimeoutSeconds > 0
            ? options.Value.PublisherConfirmTimeoutSeconds
            : 10);

        channel.WaitForConfirmsOrDie(timeout);
        cancellationToken.ThrowIfCancellationRequested();

        if (wasReturned)
        {
            throw new UnroutableRabbitMqMessageException(returnCode, returnText);
        }

        logger.LogInformation(
            "Message confirmed by broker: Exchange={Exchange}, RoutingKey={RoutingKey}, Type={EventType}, Size={SizeBytes}",
            exchange,
            routingKey,
            eventType,
            body.Length);

        return Task.CompletedTask;
    }
}
