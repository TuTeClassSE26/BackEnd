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
        message.ClaimId.Should().BeNull();
        message.ClaimExpiresAt.Should().BeNull();
        message.ConcurrencyToken.Should().NotBeEmpty();
    }

    [Fact]
    public void MarkAsPublished_WithOwningClaim_SetsPublishedAndReleasesLease()
    {
        var claimId = Guid.NewGuid();
        var message = CreateClaimedMessage(claimId);
        message.LastError = "previous failure";
        message.NextRetryAt = DateTime.UtcNow.AddMinutes(-1);

        message.MarkAsPublished(claimId);

        message.Status.Should().Be(OutboxMessageStatus.Published);
        message.PublishedAt.Should().NotBeNull();
        message.LastError.Should().BeNull();
        message.NextRetryAt.Should().BeNull();
        message.ClaimId.Should().BeNull();
        message.ClaimExpiresAt.Should().BeNull();
    }

    [Fact]
    public void MarkAsPublished_WithDifferentClaim_RejectsStalePublisher()
    {
        var ownerClaimId = Guid.NewGuid();
        var message = CreateClaimedMessage(ownerClaimId);

        var act = () => message.MarkAsPublished(Guid.NewGuid());

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*active publisher claim*");
        message.Status.Should().Be(OutboxMessageStatus.Publishing);
        message.ClaimId.Should().Be(ownerClaimId);
        message.PublishedAt.Should().BeNull();
    }

    [Fact]
    public void MarkAsFailed_WhenBelowMaxRetries_SchedulesRetryAndReleasesLease()
    {
        var claimId = Guid.NewGuid();
        var message = CreateClaimedMessage(claimId);
        var beforeFailure = DateTime.UtcNow;

        message.MarkAsFailed(
            claimId,
            "RABBITMQ_PUBLISH_FAILED",
            maxRetries: 3,
            retryDelay: TimeSpan.FromSeconds(5));

        message.Status.Should().Be(OutboxMessageStatus.Pending);
        message.RetryCount.Should().Be(1);
        message.LastError.Should().Be("RABBITMQ_PUBLISH_FAILED");
        message.NextRetryAt.Should().BeOnOrAfter(beforeFailure.AddSeconds(5));
        message.ClaimId.Should().BeNull();
        message.ClaimExpiresAt.Should().BeNull();
    }

    [Fact]
    public void MarkAsFailed_WhenRetryLimitReached_TransitionsToFailedAndReleasesLease()
    {
        var claimId = Guid.NewGuid();
        var message = CreateClaimedMessage(claimId, retryCount: 2);

        message.MarkAsFailed(claimId, "RABBITMQ_UNROUTABLE", maxRetries: 3);

        message.Status.Should().Be(OutboxMessageStatus.Failed);
        message.RetryCount.Should().Be(3);
        message.LastError.Should().Be("RABBITMQ_UNROUTABLE");
        message.NextRetryAt.Should().BeNull();
        message.ClaimId.Should().BeNull();
        message.ClaimExpiresAt.Should().BeNull();
    }

    [Fact]
    public void MarkAsFailed_BoundsPersistedError()
    {
        var claimId = Guid.NewGuid();
        var message = CreateClaimedMessage(claimId);

        message.MarkAsFailed(claimId, new string('x', 2_500));

        message.LastError.Should().HaveLength(2_000);
    }

    private static OutboxMessage CreateClaimedMessage(Guid claimId, int retryCount = 0)
        => new()
        {
            Status = OutboxMessageStatus.Publishing,
            ClaimId = claimId,
            ClaimExpiresAt = DateTime.UtcNow.AddMinutes(1),
            RetryCount = retryCount
        };
}
