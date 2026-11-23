using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class OutboxRepositoryTests
{
    [Fact]
    public async Task AddAsync_ThenClaim_TransitionsEligibleMessageToPublishing()
    {
        await using var context = CreateDbContext();
        var repository = new OutboxRepository(context);
        var message = CreateMessage("job-1");
        var claimId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        await repository.AddAsync(message);
        await context.SaveChangesAsync();

        var claimed = await repository.ClaimPendingMessagesAsync(
            claimId,
            now,
            now.AddMinutes(1),
            batchSize: 20);

        claimed.Should().ContainSingle().Which.Id.Should().Be(message.Id);
        claimed[0].Status.Should().Be(OutboxMessageStatus.Publishing);
        claimed[0].ClaimId.Should().Be(claimId);
        claimed[0].ClaimExpiresAt.Should().Be(now.AddMinutes(1));
    }

    [Fact]
    public async Task ClaimPendingMessagesAsync_ExcludesPublishedFutureRetryAndActiveLease()
    {
        await using var context = CreateDbContext();
        var repository = new OutboxRepository(context);
        var now = DateTime.UtcNow;
        var published = CreateMessage("published", OutboxMessageStatus.Published);
        var futureRetry = CreateMessage("future");
        futureRetry.NextRetryAt = now.AddMinutes(10);
        var activeLease = CreateMessage("active", OutboxMessageStatus.Publishing);
        activeLease.ClaimId = Guid.NewGuid();
        activeLease.ClaimExpiresAt = now.AddMinutes(1);
        var readyRetry = CreateMessage("ready");
        readyRetry.NextRetryAt = now.AddMinutes(-1);

        await context.OutboxMessages.AddRangeAsync(published, futureRetry, activeLease, readyRetry);
        await context.SaveChangesAsync();

        var claimed = await repository.ClaimPendingMessagesAsync(
            Guid.NewGuid(),
            now,
            now.AddMinutes(1),
            batchSize: 20);

        claimed.Should().ContainSingle().Which.Id.Should().Be(readyRetry.Id);
    }

    [Fact]
    public async Task ClaimPendingMessagesAsync_ExpiredLeaseCanBeReclaimed()
    {
        await using var context = CreateDbContext();
        var repository = new OutboxRepository(context);
        var now = DateTime.UtcNow;
        var oldClaimId = Guid.NewGuid();
        var newClaimId = Guid.NewGuid();
        var message = CreateMessage("expired", OutboxMessageStatus.Publishing);
        message.ClaimId = oldClaimId;
        message.ClaimExpiresAt = now.AddSeconds(-1);
        await context.OutboxMessages.AddAsync(message);
        await context.SaveChangesAsync();

        var claimed = await repository.ClaimPendingMessagesAsync(
            newClaimId,
            now,
            now.AddMinutes(1),
            batchSize: 1);

        claimed.Should().ContainSingle().Which.Id.Should().Be(message.Id);
        claimed[0].ClaimId.Should().Be(newClaimId);
        claimed[0].ClaimExpiresAt.Should().Be(now.AddMinutes(1));
    }

    [Fact]
    public async Task ClaimPendingMessagesAsync_SeparatePublishersCannotClaimSameActiveLease()
    {
        var databaseName = Guid.NewGuid().ToString();
        var databaseRoot = new InMemoryDatabaseRoot();
        var options = CreateOptions(databaseName, databaseRoot);
        var now = DateTime.UtcNow;
        var firstClaimId = Guid.NewGuid();
        var secondClaimId = Guid.NewGuid();
        var message = CreateMessage("job-1");

        await using (var seedContext = new ApplicationDbContext(options))
        {
            await seedContext.OutboxMessages.AddAsync(message);
            await seedContext.SaveChangesAsync();
        }

        await using var firstContext = new ApplicationDbContext(options);
        await using var secondContext = new ApplicationDbContext(options);
        var firstRepository = new OutboxRepository(firstContext);
        var secondRepository = new OutboxRepository(secondContext);

        var firstClaim = await firstRepository.ClaimPendingMessagesAsync(
            firstClaimId,
            now,
            now.AddMinutes(1),
            batchSize: 1);
        var secondClaim = await secondRepository.ClaimPendingMessagesAsync(
            secondClaimId,
            now,
            now.AddMinutes(1),
            batchSize: 1);

        firstClaim.Should().ContainSingle().Which.Id.Should().Be(message.Id);
        secondClaim.Should().BeEmpty();

        await using var verificationContext = new ApplicationDbContext(options);
        var persisted = await verificationContext.OutboxMessages.SingleAsync(m => m.Id == message.Id);
        persisted.Status.Should().Be(OutboxMessageStatus.Publishing);
        persisted.ClaimId.Should().Be(firstClaimId);
    }

    [Fact]
    public async Task Update_AfterOwningClaim_PersistsPublishedOutcome()
    {
        await using var context = CreateDbContext();
        var repository = new OutboxRepository(context);
        var message = CreateMessage("job-1");
        var claimId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        await context.OutboxMessages.AddAsync(message);
        await context.SaveChangesAsync();

        var claimed = await repository.ClaimPendingMessagesAsync(
            claimId,
            now,
            now.AddMinutes(1),
            batchSize: 1);
        claimed[0].MarkAsPublished(claimId);
        repository.Update(claimed[0]);
        await context.SaveChangesAsync();

        var updated = await context.OutboxMessages.FindAsync(message.Id);
        updated!.Status.Should().Be(OutboxMessageStatus.Published);
        updated.PublishedAt.Should().NotBeNull();
        updated.ClaimId.Should().BeNull();
    }

    private static ApplicationDbContext CreateDbContext()
        => new(CreateOptions(Guid.NewGuid().ToString(), new InMemoryDatabaseRoot()));

    private static DbContextOptions<ApplicationDbContext> CreateOptions(
        string databaseName,
        InMemoryDatabaseRoot databaseRoot)
        => new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName, databaseRoot)
            // Every test owns its InMemoryDatabaseRoot, so each context builds its own EF service provider. EF's
            // process-wide cache turns the "more than 20 providers" warning into an error depending on test order.
            .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning))
            .Options;

    private static OutboxMessage CreateMessage(
        string aggregateId,
        OutboxMessageStatus status = OutboxMessageStatus.Pending)
        => new()
        {
            Id = Guid.NewGuid(),
            EventType = "ExamImport.ProcessRequested",
            AggregateId = aggregateId,
            Payload = "{}",
            Status = status,
            CreatedAt = DateTime.UtcNow
        };
}
