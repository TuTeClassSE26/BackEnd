using System.Reflection;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Infrastructure.Messaging;

namespace TuteClass.Application.UnitTests.Infrastructure.Messaging;

public sealed class ExamImportRabbitMqConsumerTests
{
    private const string RoutingKey = ExamImportAiContract.ProgressRoutingKey;
    private readonly Mock<IRabbitMqConnection> _connection = new();
    private readonly Mock<IExamImportEventMessageProcessor> _processor = new();
    private readonly Mock<ILogger<ExamImportRabbitMqConsumer>> _logger = new();
    private readonly RabbitMqOptions _options = new()
    {
        RetryExchangeName = "test.retry",
        DeadLetterExchangeName = "test.dead-letter",
        ConsumerMaxRetryCount = 3,
        PublisherConfirmTimeoutSeconds = 5
    };

    [Fact]
    public async Task HandleDeliveryAsync_WhenDatabaseProcessingSucceeds_AcksOriginal()
    {
        var consumerChannel = CreateOpenChannel();
        var operations = new List<string>();
        consumerChannel
            .Setup(c => c.BasicAck(It.IsAny<ulong>(), It.IsAny<bool>()))
            .Callback(() => operations.Add("ack"));
        _processor
            .Setup(p => p.ProcessAsync(RoutingKey, It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<CancellationToken>()))
            .Callback(() => operations.Add("processed"))
            .Returns(Task.CompletedTask);
        using var services = CreateServices();
        using var consumer = CreateConsumer(services);
        var delivery = CreateDelivery();

        await InvokeHandleDeliveryAsync(consumer, consumerChannel.Object, delivery);

        consumerChannel.Verify(c => c.BasicAck(delivery.DeliveryTag, false), Times.Once);
        consumerChannel.Verify(c => c.BasicNack(
            It.IsAny<ulong>(),
            It.IsAny<bool>(),
            It.IsAny<bool>()), Times.Never);
        _connection.Verify(c => c.CreateModel(), Times.Never);
        operations.Should().Equal("processed", "ack");
    }

    [Fact]
    public async Task HandleDeliveryAsync_WhenTransientProcessingFails_ConfirmsRetryThenAcksOriginal()
    {
        var consumerChannel = CreateOpenChannel();
        var publishChannel = CreatePublishChannel();
        var operations = new List<string>();
        publishChannel.Channel
            .Setup(c => c.WaitForConfirmsOrDie(It.IsAny<TimeSpan>()))
            .Callback(() => operations.Add("retry-confirmed"));
        consumerChannel
            .Setup(c => c.BasicAck(It.IsAny<ulong>(), It.IsAny<bool>()))
            .Callback(() => operations.Add("ack"));
        _connection.Setup(c => c.CreateModel()).Returns(publishChannel.Channel.Object);
        _processor
            .Setup(p => p.ProcessAsync(RoutingKey, It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("database unavailable"));
        using var services = CreateServices();
        using var consumer = CreateConsumer(services);
        var delivery = CreateDelivery();

        await InvokeHandleDeliveryAsync(consumer, consumerChannel.Object, delivery);

        publishChannel.Channel.Verify(c => c.BasicPublish(
            _options.RetryExchangeName,
            RoutingKey,
            true,
            publishChannel.Properties.Object,
            delivery.Body), Times.Once);
        publishChannel.Channel.Verify(c => c.WaitForConfirmsOrDie(TimeSpan.FromSeconds(5)), Times.Once);
        publishChannel.Properties.Object.Headers.Should().ContainKey("x-retry-count")
            .WhoseValue.Should().Be(1);
        consumerChannel.Verify(c => c.BasicAck(delivery.DeliveryTag, false), Times.Once);
        consumerChannel.Verify(c => c.BasicNack(
            It.IsAny<ulong>(),
            It.IsAny<bool>(),
            It.IsAny<bool>()), Times.Never);
        operations.Should().Equal("retry-confirmed", "ack");
    }

    [Fact]
    public async Task HandleDeliveryAsync_WhenRetriesExhausted_ConfirmsDeadLetterThenAcksOriginal()
    {
        var consumerChannel = CreateOpenChannel();
        var publishChannel = CreatePublishChannel();
        _connection.Setup(c => c.CreateModel()).Returns(publishChannel.Channel.Object);
        _processor
            .Setup(p => p.ProcessAsync(RoutingKey, It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("database unavailable"));
        using var services = CreateServices();
        using var consumer = CreateConsumer(services);
        var delivery = CreateDelivery(new Dictionary<string, object>
        {
            ["x-retry-count"] = _options.ConsumerMaxRetryCount
        });

        await InvokeHandleDeliveryAsync(consumer, consumerChannel.Object, delivery);

        publishChannel.Channel.Verify(c => c.BasicPublish(
            _options.DeadLetterExchangeName,
            RoutingKey,
            true,
            publishChannel.Properties.Object,
            delivery.Body), Times.Once);
        publishChannel.Properties.Object.Headers.Should().ContainKey("x-retry-count")
            .WhoseValue.Should().Be(_options.ConsumerMaxRetryCount);
        publishChannel.Properties.Object.Headers.Should().ContainKey("x-dead-letter-reason")
            .WhoseValue.Should().Be("retry-exhausted");
        consumerChannel.Verify(c => c.BasicAck(delivery.DeliveryTag, false), Times.Once);
    }

    [Fact]
    public async Task HandleDeliveryAsync_WhenContractIsInvalid_DeadLettersWithoutRetrying()
    {
        var consumerChannel = CreateOpenChannel();
        var publishChannel = CreatePublishChannel();
        _connection.Setup(c => c.CreateModel()).Returns(publishChannel.Channel.Object);
        _processor
            .Setup(p => p.ProcessAsync(RoutingKey, It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExamImportEventContractException("invalid event"));
        using var services = CreateServices();
        using var consumer = CreateConsumer(services);
        var delivery = CreateDelivery();

        await InvokeHandleDeliveryAsync(consumer, consumerChannel.Object, delivery);

        publishChannel.Channel.Verify(c => c.BasicPublish(
            _options.DeadLetterExchangeName,
            RoutingKey,
            true,
            publishChannel.Properties.Object,
            delivery.Body), Times.Once);
        publishChannel.Properties.Object.Headers.Should().ContainKey("x-dead-letter-reason")
            .WhoseValue.Should().Be("permanent-contract-error");
        consumerChannel.Verify(c => c.BasicAck(delivery.DeliveryTag, false), Times.Once);
    }

    [Fact]
    public async Task HandleDeliveryAsync_WhenRetryPublishIsNotConfirmed_NacksOriginalForBrokerRedelivery()
    {
        var consumerChannel = CreateOpenChannel();
        var publishChannel = CreatePublishChannel();
        publishChannel.Channel
            .Setup(c => c.WaitForConfirmsOrDie(It.IsAny<TimeSpan>()))
            .Throws(new IOException("confirm timeout"));
        _connection.Setup(c => c.CreateModel()).Returns(publishChannel.Channel.Object);
        _processor
            .Setup(p => p.ProcessAsync(RoutingKey, It.IsAny<ReadOnlyMemory<byte>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("database unavailable"));
        using var services = CreateServices();
        using var consumer = CreateConsumer(services);
        var delivery = CreateDelivery();

        await InvokeHandleDeliveryAsync(consumer, consumerChannel.Object, delivery);

        consumerChannel.Verify(c => c.BasicAck(
            It.IsAny<ulong>(),
            It.IsAny<bool>()), Times.Never);
        consumerChannel.Verify(c => c.BasicNack(delivery.DeliveryTag, false, true), Times.Once);
    }

    [Fact]
    public void DeclareTopology_ConfiguresDurableRetryAndDeadLetterFlow()
    {
        var channel = new Mock<IModel>();

        InvokeDeclareTopology(channel.Object, _options);

        channel.Verify(c => c.ExchangeDeclare(
            _options.EventExchangeName,
            ExchangeType.Topic,
            true,
            false,
            It.IsAny<IDictionary<string, object>?>()), Times.Once);
        channel.Verify(c => c.QueueDeclare(
            _options.EventRetryQueueName,
            true,
            false,
            false,
            It.Is<IDictionary<string, object>>(arguments =>
                (int)arguments["x-message-ttl"] == _options.ConsumerRetryDelayMilliseconds &&
                (string)arguments["x-dead-letter-exchange"] == _options.EventExchangeName)), Times.Once);
        channel.Verify(c => c.QueueBind(
            _options.EventRetryQueueName,
            _options.RetryExchangeName,
            _options.EventRoutingKey,
            It.IsAny<IDictionary<string, object>?>()), Times.Once);
        channel.Verify(c => c.QueueBind(
            _options.EventRetryQueueName,
            _options.RetryExchangeName,
            QuestionEditAiContract.EventBindingPattern,
            It.IsAny<IDictionary<string, object>?>()), Times.Once);
        channel.Verify(c => c.QueueBind(
            _options.EventDeadLetterQueueName,
            _options.DeadLetterExchangeName,
            _options.EventRoutingKey,
            It.IsAny<IDictionary<string, object>?>()), Times.Once);
        channel.Verify(c => c.QueueBind(
            _options.EventDeadLetterQueueName,
            _options.DeadLetterExchangeName,
            QuestionEditAiContract.EventBindingPattern,
            It.IsAny<IDictionary<string, object>?>()), Times.Once);
        channel.Verify(c => c.BasicQos(0, _options.ConsumerPrefetchCount, false), Times.Once);
    }

    private ServiceProvider CreateServices()
        => new ServiceCollection()
            .AddSingleton(_processor.Object)
            .BuildServiceProvider();

    private ExamImportRabbitMqConsumer CreateConsumer(IServiceProvider services)
        => new(
            _connection.Object,
            services,
            Options.Create(_options),
            _logger.Object);

    private static Mock<IModel> CreateOpenChannel()
    {
        var channel = new Mock<IModel>();
        channel.Setup(c => c.IsOpen).Returns(true);
        return channel;
    }

    private static (Mock<IModel> Channel, Mock<IBasicProperties> Properties) CreatePublishChannel()
    {
        var channel = new Mock<IModel>();
        var properties = new Mock<IBasicProperties>();
        properties.SetupAllProperties();
        channel.Setup(c => c.CreateBasicProperties()).Returns(properties.Object);
        return (channel, properties);
    }

    private static BasicDeliverEventArgs CreateDelivery(Dictionary<string, object>? headers = null)
    {
        var properties = new Mock<IBasicProperties>();
        properties.SetupAllProperties();
        properties.Object.ContentType = "application/json";
        properties.Object.MessageId = Guid.NewGuid().ToString();
        properties.Object.CorrelationId = Guid.NewGuid().ToString();
        properties.Object.Headers = headers;

        return new BasicDeliverEventArgs
        {
            DeliveryTag = 42,
            RoutingKey = RoutingKey,
            Body = Encoding.UTF8.GetBytes("{}"),
            BasicProperties = properties.Object
        };
    }

    private static async Task InvokeHandleDeliveryAsync(
        ExamImportRabbitMqConsumer consumer,
        IModel channel,
        BasicDeliverEventArgs delivery)
    {
        var method = typeof(ExamImportRabbitMqConsumer).GetMethod(
            "HandleDeliveryAsync",
            BindingFlags.Instance | BindingFlags.NonPublic);
        method.Should().NotBeNull();
        var task = method!.Invoke(consumer, [channel, delivery, CancellationToken.None]) as Task;
        task.Should().NotBeNull();
        await task!;
    }

    private static void InvokeDeclareTopology(IModel channel, RabbitMqOptions options)
    {
        var method = typeof(ExamImportRabbitMqConsumer).GetMethod(
            "DeclareTopology",
            BindingFlags.Static | BindingFlags.NonPublic);
        method.Should().NotBeNull();
        method!.Invoke(null, [channel, options]);
    }
}
