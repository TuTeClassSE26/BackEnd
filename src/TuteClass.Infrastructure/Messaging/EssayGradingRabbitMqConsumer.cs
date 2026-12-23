using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Infrastructure.Messaging;

public sealed class EssayGradingRabbitMqConsumer(
    IRabbitMqConnection connection,
    IServiceProvider serviceProvider,
    IOptions<RabbitMqOptions> options,
    ILogger<EssayGradingRabbitMqConsumer> logger) : BackgroundService
{
    private const string RetryCountHeader = "x-retry-count";
    private static readonly string[] EventRoutingKeys =
    [
        EssayGradingAiContract.ProgressRoutingKey,
        EssayGradingAiContract.CompletedRoutingKey,
        EssayGradingAiContract.FailedRoutingKey,
        EssayGradingAiContract.RubricBatchCompletedRoutingKey,
        EssayGradingAiContract.RubricBatchFailedRoutingKey,
        EssayGradingAiContract.SubmissionGradingCompletedRoutingKey,
        EssayGradingAiContract.SubmissionGradingFailedRoutingKey
    ];
    private IModel? _channel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Essay grading RabbitMQ consumer is disabled.");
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
                        logger.LogWarning("Essay grading RabbitMQ consumer channel closed: ReplyCode={ReplyCode}", args.ReplyCode);
                    }

                    channelClosed.TrySetResult();
                };

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.Received += (_, args) => HandleDeliveryAsync(channel, args, stoppingToken);
                channel.BasicConsume(options.Value.EssayGradingEventQueueName, autoAck: false, consumer);

                logger.LogInformation(
                    "Essay grading consumer is listening: Queue={Queue}, Exchange={Exchange}, Binding={Binding}",
                    options.Value.EssayGradingEventQueueName,
                    options.Value.EventExchangeName,
                    string.Join(", ", EventRoutingKeys));

                await channelClosed.Task.WaitAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Essay grading consumer initialization or channel failed; retrying.");
            }
            finally
            {
                try
                {
                    _channel?.Dispose();
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Failed to dispose the Essay grading RabbitMQ consumer channel.");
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
        using var scope = serviceProvider.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<IEssayGradingEventMessageProcessor>();

        try
        {
            await processor.ProcessAsync(delivery.RoutingKey, delivery.Body, stoppingToken);
            // Settle only once the result is stored: a message that ends in the DLQ leaves its hold
            // unsettled, and the expiry job releases it instead of billing a result the teacher never got.
            // Settlement is idempotent, so a redelivered (already processed) event settles at most once.
            await AiCreditEventSettlement.TrySettleAsync(serviceProvider, delivery, logger, stoppingToken);
            consumerChannel.BasicAck(delivery.DeliveryTag, multiple: false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            NackForBrokerRedelivery(consumerChannel, delivery.DeliveryTag);
        }
        catch (Exception ex)
        {
            var retryCount = GetRetryCount(delivery.BasicProperties);
            var isPermanent = IsPermanent(ex);

            logger.LogWarning(
                ex,
                "Failed to process Essay Grading RabbitMQ event: RoutingKey={RoutingKey}, RetryCount={RetryCount}, IsPermanent={IsPermanent}",
                delivery.RoutingKey,
                retryCount,
                isPermanent);

            if (isPermanent || retryCount >= options.Value.ConsumerMaxRetryCount)
            {
                var deadLetterReason = ex is NotSupportedException
                    ? "UNSUPPORTED_ROUTING_KEY"
                    : isPermanent ? "PERMANENT_SCHEMA_OR_PARSE_ERROR" : "MAX_RETRIES_EXCEEDED";
                await RepublishThenAckAsync(
                    consumerChannel,
                    delivery,
                    options.Value.DeadLetterExchangeName,
                    retryCount,
                    deadLetterReason);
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

        channel.QueueDeclare(settings.EssayGradingEventQueueName, durable: true, exclusive: false, autoDelete: false, arguments: null);
        // Durable queues retain bindings; remove the previous wildcard and command-exchange bindings.
        foreach (var legacyPattern in new[] { EssayGradingAiContract.EventBindingPattern, settings.EssayGradingEventRoutingKey }.Distinct())
        {
            channel.QueueUnbind(settings.EssayGradingEventQueueName, settings.EventExchangeName, legacyPattern, null);
        }
        channel.ExchangeDeclare(settings.CommandExchangeName, ExchangeType.Topic, durable: true, autoDelete: false);
        foreach (var routingKey in EventRoutingKeys)
        {
            channel.QueueUnbind(settings.EssayGradingEventQueueName, settings.CommandExchangeName, routingKey, null);
            channel.QueueBind(settings.EssayGradingEventQueueName, settings.EventExchangeName, routingKey);
        }
        channel.QueueUnbind(settings.EssayGradingEventQueueName, settings.CommandExchangeName, EssayGradingAiContract.EventBindingPattern, null);

        channel.QueueDeclare(
            settings.EssayGradingEventRetryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object>
            {
                ["x-message-ttl"] = settings.ConsumerRetryDelayMilliseconds,
                ["x-dead-letter-exchange"] = settings.EventExchangeName
            });
        foreach (var legacyPattern in new[] { EssayGradingAiContract.EventBindingPattern, settings.EssayGradingEventRoutingKey }.Distinct())
        {
            channel.QueueUnbind(settings.EssayGradingEventRetryQueueName, settings.RetryExchangeName, legacyPattern, null);
        }
        foreach (var routingKey in EventRoutingKeys)
        {
            channel.QueueBind(settings.EssayGradingEventRetryQueueName, settings.RetryExchangeName, routingKey);
        }

        channel.QueueDeclare(
            settings.EssayGradingEventDeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);
        // Include unsupported keys within these families without capturing exam-import dead letters.
        foreach (var pattern in new[] { "essay.grading.#", "rubric.generate.batch.#", "submission.grading.#" })
        {
            channel.QueueBind(settings.EssayGradingEventDeadLetterQueueName, settings.DeadLetterExchangeName, pattern);
        }

        channel.BasicQos(prefetchSize: 0, prefetchCount: settings.ConsumerPrefetchCount, global: false);
    }

    private static bool IsPermanent(Exception exception)
        => exception is JsonException or NotSupportedException;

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
            int intValue => intValue,
            long longValue => (int)longValue,
            byte[] bytes when int.TryParse(System.Text.Encoding.UTF8.GetString(bytes), out var parsed) => parsed,
            _ => 0
        };
    }

    private static void CopyProperties(IBasicProperties source, IBasicProperties destination)
    {
        destination.ContentType = source.ContentType;
        destination.ContentEncoding = source.ContentEncoding;
        destination.DeliveryMode = source.DeliveryMode;
        destination.Priority = source.Priority;
        destination.CorrelationId = source.CorrelationId;
        destination.ReplyTo = source.ReplyTo;
        destination.Expiration = source.Expiration;
        destination.MessageId = source.MessageId;
        destination.Timestamp = source.Timestamp;
        destination.Type = source.Type;
        destination.UserId = source.UserId;
        destination.AppId = source.AppId;
    }

    private void NackForBrokerRedelivery(IModel consumerChannel, ulong deliveryTag)
    {
        try
        {
            consumerChannel.BasicNack(deliveryTag, multiple: false, requeue: true);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to nack RabbitMQ delivery {DeliveryTag} for broker redelivery.", deliveryTag);
        }
    }
}
