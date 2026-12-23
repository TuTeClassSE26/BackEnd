using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Infrastructure.Messaging;

public sealed class ExamImportRabbitMqConsumer(
    IRabbitMqConnection connection,
    IServiceProvider serviceProvider,
    IOptions<RabbitMqOptions> options,
    ILogger<ExamImportRabbitMqConsumer> logger) : BackgroundService
{
    private const string RetryCountHeader = "x-retry-count";
    private IModel? _channel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Exam import RabbitMQ consumer is disabled.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!connection.IsConnected && !connection.TryConnect())
                {
                    throw new InvalidOperationException("RabbitMQ is unavailable.");
                }

                var channel = connection.CreateModel();
                _channel = channel;
                DeclareTopology(channel, options.Value);

                var channelClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                channel.ModelShutdown += (_, args) =>
                {
                    if (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning("RabbitMQ consumer channel closed: ReplyCode={ReplyCode}", args.ReplyCode);
                    }

                    channelClosed.TrySetResult();
                };

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.Received += (_, args) => HandleDeliveryAsync(channel, args, stoppingToken);
                channel.BasicConsume(options.Value.EventQueueName, autoAck: false, consumer);

                logger.LogInformation(
                    "Exam import consumer is listening: Queue={Queue}, Exchange={Exchange}, Binding={Binding}",
                    options.Value.EventQueueName,
                    options.Value.EventExchangeName,
                    options.Value.EventRoutingKey);

                await channelClosed.Task.WaitAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Exam import consumer initialization or channel failed; retrying.");
            }
            finally
            {
                try
                {
                    _channel?.Dispose();
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to dispose the RabbitMQ consumer channel.");
                }

                _channel = null;
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(options.Value.ConsumerReconnectDelaySeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task HandleDeliveryAsync(
        IModel consumerChannel,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken)
    {
        try
        {
            await AiCreditEventSettlement.TrySettleAsync(serviceProvider, delivery, logger, stoppingToken);
            using var scope = serviceProvider.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<IExamImportEventMessageProcessor>();
            await processor.ProcessAsync(delivery.RoutingKey, delivery.Body, stoppingToken);
            consumerChannel.BasicAck(delivery.DeliveryTag, multiple: false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            NackForBrokerRedelivery(consumerChannel, delivery.DeliveryTag);
        }
        catch (Exception ex) when (IsPermanent(ex))
        {
            logger.LogWarning(
                "Dead-lettering permanent AI event: RoutingKey={RoutingKey}, Reason={Reason}",
                delivery.RoutingKey,
                ex.GetType().Name);
            await RepublishThenAckAsync(
                consumerChannel,
                delivery,
                options.Value.DeadLetterExchangeName,
                GetRetryCount(delivery.BasicProperties),
                "permanent-contract-error");
        }
        catch (Exception ex)
        {
            var retryCount = GetRetryCount(delivery.BasicProperties);
            logger.LogError(
                ex,
                "Transient AI event processing failure: RoutingKey={RoutingKey}, Attempt={Attempt}/{MaxAttempts}",
                delivery.RoutingKey,
                retryCount + 1,
                options.Value.ConsumerMaxRetryCount + 1);

            if (retryCount >= options.Value.ConsumerMaxRetryCount)
            {
                await RepublishThenAckAsync(
                    consumerChannel,
                    delivery,
                    options.Value.DeadLetterExchangeName,
                    retryCount,
                    "retry-exhausted");
            }
            else
            {
                await RepublishThenAckAsync(
                    consumerChannel,
                    delivery,
                    options.Value.RetryExchangeName,
                    retryCount + 1,
                    null);
            }
        }
    }

    private async Task RepublishThenAckAsync(
        IModel consumerChannel,
        BasicDeliverEventArgs delivery,
        string targetExchange,
        int retryCount,
        string? deadLetterReason)
    {
        try
        {
            using var publishChannel = connection.CreateModel();
            publishChannel.ConfirmSelect();

            var wasReturned = false;
            publishChannel.BasicReturn += (_, _) => wasReturned = true;

            var properties = publishChannel.CreateBasicProperties();
            CopyProperties(delivery.BasicProperties, properties);
            properties.Persistent = true;
            properties.Headers = delivery.BasicProperties.Headers is null
                ? new Dictionary<string, object>()
                : new Dictionary<string, object>(delivery.BasicProperties.Headers);
            properties.Headers[RetryCountHeader] = retryCount;
            if (deadLetterReason is not null) properties.Headers["x-dead-letter-reason"] = deadLetterReason;

            publishChannel.BasicPublish(
                targetExchange,
                delivery.RoutingKey,
                mandatory: true,
                properties,
                delivery.Body);
            publishChannel.WaitForConfirmsOrDie(
                TimeSpan.FromSeconds(options.Value.PublisherConfirmTimeoutSeconds));

            if (wasReturned)
            {
                throw new InvalidOperationException("RabbitMQ returned the retry/dead-letter message as unroutable.");
            }

            consumerChannel.BasicAck(delivery.DeliveryTag, multiple: false);
            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Could not confirm retry/dead-letter publication; original delivery will be requeued. RoutingKey={RoutingKey}",
                delivery.RoutingKey);
            NackForBrokerRedelivery(consumerChannel, delivery.DeliveryTag);
        }
    }

    private static void DeclareTopology(IModel channel, RabbitMqOptions settings)
    {
        channel.ExchangeDeclare(settings.EventExchangeName, ExchangeType.Topic, durable: true, autoDelete: false);
        channel.ExchangeDeclare(settings.RetryExchangeName, ExchangeType.Topic, durable: true, autoDelete: false);
        channel.ExchangeDeclare(settings.DeadLetterExchangeName, ExchangeType.Topic, durable: true, autoDelete: false);

        channel.QueueDeclare(settings.EventQueueName, durable: true, exclusive: false, autoDelete: false, arguments: null);
        foreach (var pattern in EventBindingPatterns(settings))
        {
            channel.QueueBind(settings.EventQueueName, settings.EventExchangeName, pattern);
        }

        channel.QueueDeclare(
            settings.EventRetryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object>
            {
                ["x-message-ttl"] = settings.ConsumerRetryDelayMilliseconds,
                ["x-dead-letter-exchange"] = settings.EventExchangeName
            });
        foreach (var pattern in EventBindingPatterns(settings))
        {
            channel.QueueBind(settings.EventRetryQueueName, settings.RetryExchangeName, pattern);
        }

        channel.QueueDeclare(
            settings.EventDeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);
        foreach (var pattern in EventBindingPatterns(settings))
        {
            channel.QueueBind(settings.EventDeadLetterQueueName, settings.DeadLetterExchangeName, pattern);
        }

        channel.BasicQos(prefetchSize: 0, prefetchCount: settings.ConsumerPrefetchCount, global: false);
    }

    internal static IReadOnlyList<string> EventBindingPatterns(RabbitMqOptions settings)
    {
        return new[]
            {
                settings.EventRoutingKey,
                QuestionEditAiContract.EventBindingPattern,
                AssignmentGenerateAiContract.EventBindingPattern,
                StemVisualContract.EventBindingPattern
            }
            .Where(pattern => !string.IsNullOrWhiteSpace(pattern))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool IsPermanent(Exception exception)
        => exception is JsonException or NotSupportedException or ExamImportEventContractException
            || exception is TuteClass.Application.Common.Exceptions.ConflictException { Code: "STEM_VISUAL_CONFLICT" };

    private static int GetRetryCount(IBasicProperties properties)
    {
        if (properties.Headers is null ||
            !properties.Headers.TryGetValue(RetryCountHeader, out var value) ||
            value is null)
        {
            return 0;
        }

        return value switch
        {
            byte number => number,
            short number => number,
            int number => number,
            long number when number <= int.MaxValue => (int)number,
            byte[] bytes when int.TryParse(System.Text.Encoding.UTF8.GetString(bytes), out var parsed) => parsed,
            _ => 0
        };
    }

    private static void CopyProperties(IBasicProperties source, IBasicProperties target)
    {
        target.ContentType = source.ContentType ?? "application/json";
        target.ContentEncoding = source.ContentEncoding ?? "utf-8";
        target.MessageId = source.MessageId;
        target.CorrelationId = source.CorrelationId;
        target.Type = source.Type;
        target.AppId = source.AppId;
        target.Timestamp = source.Timestamp;
    }

    private static void NackForBrokerRedelivery(IModel channel, ulong deliveryTag)
    {
        if (channel.IsOpen)
        {
            channel.BasicNack(deliveryTag, multiple: false, requeue: true);
        }
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        base.Dispose();
    }
}
