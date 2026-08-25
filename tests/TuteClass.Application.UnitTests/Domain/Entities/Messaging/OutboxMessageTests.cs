using FluentAssertions;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Domain.Entities.Messaging;

public sealed class OutboxMessageTests
{
    [Fact]
    public void NewOutboxMessage_HasExpectedDefaults()
    {
        var message = new OutboxMessage();

        message.Id.Should().NotBeEmpty();
        message.Status.Should().Be(OutboxMessageStatus.Pending);
        message.RetryCount.Should().Be(0);
        message.LastError.Should().BeNull();
        message.PublishedAt.Should().BeNull();
        message.NextRetryAt.Should().BeNull();
    }

    [Fact]
    public void MarkAsPublished_SetsPublishedStatusAndTimestamp()
    {
        var message = new OutboxMessage();

        message.MarkAsPublished();

        message.Status.Should().Be(OutboxMessageStatus.Published);
        message.PublishedAt.Should().NotBeNull();
        message.LastError.Should().BeNull();
    }

    [Fact]
    public void MarkAsFailed_WhenBelowMaxRetries_StaysPendingWithNextRetryAt()
    {
        var message = new OutboxMessage();

        message.MarkAsFailed("Temporary broker disconnect", maxRetries: 3, retryDelay: TimeSpan.FromSeconds(5));

        message.Status.Should().Be(OutboxMessageStatus.Pending);
        message.RetryCount.Should().Be(1);
        message.LastError.Should().Be("Temporary broker disconnect");
        message.NextRetryAt.Should().NotBeNull();
        message.NextRetryAt.Should().BeAfter(DateTime.UtcNow.AddSeconds(4));
    }

    [Fact]
    public void MarkAsFailed_WhenReachesMaxRetries_TransitionsToFailed()
    {
        var message = new OutboxMessage { RetryCount = 2 };

        message.MarkAsFailed("Persistent broker error", maxRetries: 3);

        message.Status.Should().Be(OutboxMessageStatus.Failed);
        message.RetryCount.Should().Be(3);
        message.LastError.Should().Be("Persistent broker error");
        message.NextRetryAt.Should().BeNull();
    }
}
