using System.Reflection;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Infrastructure.Messaging;

namespace TuteClass.Application.UnitTests.Infrastructure.Messaging;

public sealed class EssayGradingRabbitMqConsumerTests
{
    [Fact]
    public void Topology_RemovesLegacyBindingsAndBindsOnlySupportedEvents()
    {
        var channel = new Mock<IModel>();
        var options = new RabbitMqOptions();
        typeof(EssayGradingRabbitMqConsumer).GetMethod("DeclareTopology", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [channel.Object, options]);

        string[] keys = [EssayGradingAiContract.ProgressRoutingKey, EssayGradingAiContract.CompletedRoutingKey,
            EssayGradingAiContract.FailedRoutingKey, EssayGradingAiContract.RubricBatchCompletedRoutingKey,
            EssayGradingAiContract.RubricBatchFailedRoutingKey, EssayGradingAiContract.SubmissionGradingCompletedRoutingKey,
            EssayGradingAiContract.SubmissionGradingFailedRoutingKey];
        foreach (var key in keys)
        {
            channel.Verify(c => c.QueueBind(options.EssayGradingEventQueueName, options.EventExchangeName, key, null), Times.Once);
            channel.Verify(c => c.QueueBind(options.EssayGradingEventRetryQueueName, options.RetryExchangeName, key, null), Times.Once);
            channel.Verify(c => c.QueueUnbind(options.EssayGradingEventQueueName, options.CommandExchangeName, key, null), Times.Once);
        }
        channel.Verify(c => c.QueueUnbind(options.EssayGradingEventQueueName, options.EventExchangeName, EssayGradingAiContract.EventBindingPattern, null), Times.Once);
        channel.Verify(c => c.QueueUnbind(options.EssayGradingEventRetryQueueName, options.RetryExchangeName, EssayGradingAiContract.EventBindingPattern, null), Times.Once);
        channel.Verify(c => c.QueueBind(options.EssayGradingEventQueueName, options.EventExchangeName, It.IsAny<string>(), null), Times.Exactly(7));
        channel.Verify(c => c.QueueBind(It.IsAny<string>(), options.CommandExchangeName, It.IsAny<string>(), null), Times.Never);
    }

    [Fact]
    public async Task UnsupportedCommand_IsDeadLetteredImmediatelyAfterConfirmation()
    {
        var processor = new EssayGradingEventMessageProcessor(new Mock<IEssayGradingEventService>(MockBehavior.Strict).Object);
        var body = Encoding.UTF8.GetBytes("{}");
        await Assert.ThrowsAsync<NotSupportedException>(() => processor.ProcessAsync(EssayGradingAiContract.RequestedRoutingKey, body));
        using var services = new ServiceCollection().AddSingleton<IEssayGradingEventMessageProcessor>(processor).BuildServiceProvider();
        var connection = new Mock<IRabbitMqConnection>();
        var publishChannel = new Mock<IModel>();
        var properties = new Mock<IBasicProperties>();
        properties.SetupAllProperties();
        publishChannel.Setup(c => c.CreateBasicProperties()).Returns(properties.Object);
        connection.Setup(c => c.CreateModel()).Returns(publishChannel.Object);
        var options = new RabbitMqOptions();
        using var consumer = new EssayGradingRabbitMqConsumer(connection.Object, services, Options.Create(options), NullLogger<EssayGradingRabbitMqConsumer>.Instance);
        var channel = new Mock<IModel>();
        var operations = new List<string>();
        publishChannel.Setup(c => c.WaitForConfirmsOrDie(It.IsAny<TimeSpan>())).Callback(() => operations.Add("confirm"));
        channel.Setup(c => c.BasicAck(42, false)).Callback(() => operations.Add("ack"));
        var delivery = new BasicDeliverEventArgs
        {
            DeliveryTag = 42, RoutingKey = EssayGradingAiContract.RequestedRoutingKey,
            Body = body, BasicProperties = new Mock<IBasicProperties>().Object
        };
        await (Task)typeof(EssayGradingRabbitMqConsumer).GetMethod("HandleDeliveryAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(consumer, [channel.Object, delivery, CancellationToken.None])!;
        publishChannel.Verify(c => c.BasicPublish(options.DeadLetterExchangeName, delivery.RoutingKey, true, properties.Object, delivery.Body), Times.Once);
        publishChannel.Verify(c => c.BasicPublish(options.RetryExchangeName, It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<IBasicProperties>(), It.IsAny<ReadOnlyMemory<byte>>()), Times.Never);
        Assert.Equal(0, properties.Object.Headers["x-retry-count"]);
        Assert.Equal("UNSUPPORTED_ROUTING_KEY", properties.Object.Headers["x-dead-letter-reason"]);
        Assert.Equal(new[] { "confirm", "ack" }, operations);
    }
}
