using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TuteClass.Infrastructure.Messaging;

namespace TuteClass.Application.UnitTests.Infrastructure.Messaging;

public sealed class RabbitMqPublisherTests
{
    private readonly Mock<IRabbitMqConnection> _connectionMock = new();
    private readonly Mock<IModel> _channelMock = new();
    private readonly Mock<IBasicProperties> _propertiesMock = new();
    private readonly Mock<ILogger<RabbitMqPublisher>> _loggerMock = new();
    private readonly RabbitMqPublisher _publisher;

    public RabbitMqPublisherTests()
    {
        _propertiesMock.SetupAllProperties();
        _channelMock.Setup(m => m.CreateBasicProperties()).Returns(_propertiesMock.Object);
        _connectionMock.Setup(c => c.IsConnected).Returns(true);
        _connectionMock.Setup(c => c.CreateModel()).Returns(_channelMock.Object);

        _publisher = new RabbitMqPublisher(
            _connectionMock.Object,
            Options.Create(new RabbitMqOptions { PublisherConfirmTimeoutSeconds = 5 }),
            _loggerMock.Object);
    }

    [Fact]
    public async Task PublishWithConfirmAsync_PublishesMandatoryPersistentMessageWithStableIdentity()
    {
        var messageId = Guid.NewGuid();
        var correlationId = Guid.NewGuid().ToString();

        await _publisher.PublishWithConfirmAsync(
            "test.exchange",
            "test.route",
            "ExamImport.ProcessRequested",
            "{\"jobId\":\"123\"}",
            messageId,
            correlationId);

        _channelMock.Verify(m => m.ConfirmSelect(), Times.Once);
        _channelMock.Verify(m => m.ExchangeDeclare(
            "test.exchange",
            ExchangeType.Topic,
            true,
            false,
            null), Times.Once);
        _channelMock.Verify(m => m.BasicPublish(
            "test.exchange",
            "test.route",
            true,
            _propertiesMock.Object,
            It.IsAny<ReadOnlyMemory<byte>>()), Times.Once);
        _channelMock.Verify(m => m.WaitForConfirmsOrDie(TimeSpan.FromSeconds(5)), Times.Once);

        _propertiesMock.Object.Persistent.Should().BeTrue();
        _propertiesMock.Object.ContentType.Should().Be("application/json");
        _propertiesMock.Object.Type.Should().Be("ExamImport.ProcessRequested");
        _propertiesMock.Object.MessageId.Should().Be(messageId.ToString());
        _propertiesMock.Object.CorrelationId.Should().Be(correlationId);
        _channelMock.Verify(m => m.Dispose(), Times.Once);
    }

    [Fact]
    public async Task PublishWithConfirmAsync_WhenBrokerReturnsUnroutable_ThrowsAfterConfirm()
    {
        var returnedProperties = new Mock<IBasicProperties>().Object;
        _channelMock
            .Setup(m => m.BasicPublish(
                "test.exchange",
                "missing.route",
                true,
                It.IsAny<IBasicProperties>(),
                It.IsAny<ReadOnlyMemory<byte>>()))
            .Callback(() => _channelMock.Raise(
                m => m.BasicReturn += null,
                new BasicReturnEventArgs
                {
                    ReplyCode = 312,
                    ReplyText = "NO_ROUTE",
                    Exchange = "test.exchange",
                    RoutingKey = "missing.route",
                    BasicProperties = returnedProperties,
                    Body = ReadOnlyMemory<byte>.Empty
                }));

        var act = () => _publisher.PublishWithConfirmAsync(
            "test.exchange",
            "missing.route",
            "ExamImport.ProcessRequested",
            "{}",
            Guid.NewGuid(),
            Guid.NewGuid().ToString());

        var exception = await act.Should().ThrowAsync<UnroutableRabbitMqMessageException>();
        exception.Which.ReplyCode.Should().Be(312);
        _channelMock.Verify(m => m.WaitForConfirmsOrDie(It.IsAny<TimeSpan>()), Times.Once);
        _channelMock.Verify(m => m.Dispose(), Times.Once);
    }

    [Fact]
    public async Task PublishWithConfirmAsync_WhenBrokerDoesNotConfirm_PropagatesAndDisposesChannel()
    {
        _channelMock
            .Setup(m => m.WaitForConfirmsOrDie(It.IsAny<TimeSpan>()))
            .Throws(new IOException("publisher confirm timed out"));

        var act = () => _publisher.PublishWithConfirmAsync(
            "test.exchange",
            "test.route",
            "ExamImport.ProcessRequested",
            "{}",
            Guid.NewGuid(),
            Guid.NewGuid().ToString());

        await act.Should().ThrowAsync<IOException>()
            .WithMessage("publisher confirm timed out");
        _channelMock.Verify(m => m.Dispose(), Times.Once);
    }

    [Fact]
    public async Task PublishWithConfirmAsync_WhenConnectionCannotBeEstablished_ThrowsWithoutCreatingChannel()
    {
        _connectionMock.Setup(c => c.IsConnected).Returns(false);
        _connectionMock.Setup(c => c.TryConnect()).Returns(false);

        var act = () => _publisher.PublishWithConfirmAsync(
            "test.exchange",
            "test.route",
            "ExamImport.ProcessRequested",
            "{}",
            Guid.NewGuid(),
            Guid.NewGuid().ToString());

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*RabbitMQ connection is not available*");
        _connectionMock.Verify(c => c.CreateModel(), Times.Never);
    }

    [Fact]
    public async Task PublishWithConfirmAsync_WhenAlreadyCancelled_DoesNotPublish()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var act = () => _publisher.PublishWithConfirmAsync(
            "test.exchange",
            "test.route",
            "ExamImport.ProcessRequested",
            "{}",
            Guid.NewGuid(),
            Guid.NewGuid().ToString(),
            cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _connectionMock.Verify(c => c.CreateModel(), Times.Never);
        _channelMock.Verify(m => m.BasicPublish(
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<bool>(),
            It.IsAny<IBasicProperties>(),
            It.IsAny<ReadOnlyMemory<byte>>()), Times.Never);
    }
}
