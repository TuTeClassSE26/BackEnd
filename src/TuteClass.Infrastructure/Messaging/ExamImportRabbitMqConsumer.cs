using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models.AiContracts;

namespace TuteClass.Infrastructure.Messaging;

public sealed class ExamImportRabbitMqConsumer(
    IRabbitMqConnection connection,
    IServiceProvider serviceProvider,
    IOptions<RabbitMqOptions> options,
    ILogger<ExamImportRabbitMqConsumer> logger) : BackgroundService
{
    private IModel? _channel;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("ExamImportRabbitMqConsumer is disabled in configuration.");
            return Task.CompletedTask;
        }

        try
        {
            if (!connection.IsConnected)
            {
                connection.TryConnect();
            }

            if (!connection.IsConnected)
            {
                logger.LogWarning("RabbitMQ connection is not established. Consumer will not start immediately.");
                return Task.CompletedTask;
            }

            _channel = connection.CreateModel();

            var opt = options.Value;

            // Declare exchange
            _channel.ExchangeDeclare(
                exchange: opt.ExchangeName,
                type: ExchangeType.Topic,
                durable: true,
                autoDelete: false);

            // Declare queue
            _channel.QueueDeclare(
                queue: opt.EventQueueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null);

            // Bind queue to exchange with routing pattern
            _channel.QueueBind(
                queue: opt.EventQueueName,
                exchange: opt.ExchangeName,
                routingKey: opt.EventRoutingKey);

            // Set QoS prefetch count
            _channel.BasicQos(prefetchSize: 0, prefetchCount: 10, global: false);

            var consumer = new AsyncEventingBasicConsumer(_channel);
            consumer.Received += async (_, ea) =>
            {
                try
                {
                    await ProcessEventMessageAsync(ea, stoppingToken);
                    _channel.BasicAck(ea.DeliveryTag, multiple: false);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error processing RabbitMQ AI event for RoutingKey={RoutingKey}", ea.RoutingKey);
                    // Nack with requeue
                    _channel.BasicNack(ea.DeliveryTag, multiple: false, requeue: true);
                }
            };

            _channel.BasicConsume(
                queue: opt.EventQueueName,
                autoAck: false,
                consumer: consumer);

            logger.LogInformation(
                "ExamImportRabbitMqConsumer started listening on Queue={Queue}, Exchange={Exchange}, RoutingKey={RoutingKey}",
                opt.EventQueueName,
                opt.ExchangeName,
                opt.EventRoutingKey);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to initialize ExamImportRabbitMqConsumer.");
        }

        return Task.CompletedTask;
    }

    private async Task ProcessEventMessageAsync(BasicDeliverEventArgs ea, CancellationToken cancellationToken)
    {
        var body = ea.Body.ToArray();
        var messageJson = Encoding.UTF8.GetString(body);

        using var doc = JsonDocument.Parse(messageJson);
        var root = doc.RootElement;

        var eventType = root.TryGetProperty("eventType", out var etProp)
            ? etProp.GetString()?.ToUpperInvariant()
            : null;

        using var scope = serviceProvider.CreateScope();
        var eventService = scope.ServiceProvider.GetRequiredService<IExamImportEventService>();

        var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        switch (eventType)
        {
            case "PROGRESS":
                var progressEvt = JsonSerializer.Deserialize<ExamImportProgressEvent>(messageJson, jsonOptions);
                if (progressEvt is not null)
                {
                    await eventService.HandleProgressEventAsync(progressEvt, cancellationToken);
                }
                break;

            case "COMPLETED":
                var completedEvt = JsonSerializer.Deserialize<ExamImportCompletedEvent>(messageJson, jsonOptions);
                if (completedEvt is not null)
                {
                    await eventService.HandleCompletedEventAsync(completedEvt, cancellationToken);
                }
                break;

            case "FAILED":
                var failedEvt = JsonSerializer.Deserialize<ExamImportFailedEvent>(messageJson, jsonOptions);
                if (failedEvt is not null)
                {
                    await eventService.HandleFailedEventAsync(failedEvt, cancellationToken);
                }
                break;

            default:
                logger.LogWarning("Unknown AI event type '{EventType}' received for RoutingKey={RoutingKey}", eventType, ea.RoutingKey);
                break;
        }
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        base.Dispose();
    }
}
