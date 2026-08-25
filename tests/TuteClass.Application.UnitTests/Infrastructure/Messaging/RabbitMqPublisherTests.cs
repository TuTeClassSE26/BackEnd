using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using RabbitMQ.Client;
using TuteClass.Infrastructure.Messaging;

namespace TuteClass.Application.UnitTests.Infrastructure.Messaging;

public sealed class RabbitMqPublisherTests
{
    private readonly Mock<IRabbitMqConnection> _connectionMock = new();
    private readonly Mock<IModel> _channelMock = new();
    private readonly Mock<ILogger<RabbitMqPublisher>> _loggerMock = new();
    private readonly IOptions<RabbitMqOptions> _options = Options.Create(new RabbitMqOptions
    {
        ExchangeName = "test.exchange",
        CommandRoutingKey = "test.route",
        PublisherConfirmTimeoutSeconds = 5
    });

    private readonly RabbitMqPublisher _publisher;

    public RabbitMqPublisherTests()
    {
        _publisher = new RabbitMqPublisher(
            _connectionMock.Object,
            _options,
            _loggerMock.Object);
    }

    [Fact]
    public async Task PublishWithConfirmAsync_WhenConnected_EnablesConfirmAndPublishes()
    {
        // Arrange
        _connectionMock.Setup(c => c.IsConnected).Returns(true);
        _connectionMock.Setup(c => c.CreateModel()).Returns(_channelMock.Object);

        var basicPropertiesMock = new Mock<IBasicProperties>();
        _channelMock.Setup(m => m.CreateBasicProperties()).Returns(basicPropertiesMock.Object);

        // Act
        await _publisher.PublishWithConfirmAsync(
            "test.exchange",
            "test.route",
            "ExamImport.ProcessRequested",
            "{\"jobId\":\"123\"}");

        // Assert
        _channelMock.Verify(m => m.ConfirmSelect(), Times.Once);
        _channelMock.Verify(m => m.BasicPublish(
            "test.exchange",
            "test.route",
            false,
            It.IsAny<IBasicProperties>(),
            It.IsAny<ReadOnlyMemory<byte>>()), Times.Once);

        _channelMock.Verify(m => m.WaitForConfirmsOrDie(It.IsAny<TimeSpan>()), Times.Once);
    }

    [Fact]
    public async Task PublishWithConfirmAsync_WhenConnectionCannotBeEstablished_ThrowsInvalidOperationException()
    {
        // Arrange
        _connectionMock.Setup(c => c.IsConnected).Returns(false);
        _connectionMock.Setup(c => c.TryConnect()).Returns(false);

        // Act
        var act = () => _publisher.PublishWithConfirmAsync(
            "test.exchange",
            "test.route",
            "ExamImport.ProcessRequested",
            "{\"jobId\":\"123\"}");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*RabbitMQ connection is not available*");
    }
}
