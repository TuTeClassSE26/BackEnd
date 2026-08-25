using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class OutboxRepositoryTests
{
    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task AddAsync_SavesPendingMessage_And_GetPendingMessagesAsync_ReturnsIt()
    {
        await using var context = CreateDbContext();
        var repository = new OutboxRepository(context);

        var message = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = "ExamImport.ProcessRequested",
            AggregateId = "job-1",
            Payload = "{}",
            Status = OutboxMessageStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await repository.AddAsync(message);
        await context.SaveChangesAsync();

        var pending = await repository.GetPendingMessagesAsync();
        pending.Should().HaveCount(1);
        pending[0].Id.Should().Be(message.Id);
    }

    [Fact]
    public async Task GetPendingMessagesAsync_ExcludesPublishedAndFutureRetries()
    {
        await using var context = CreateDbContext();
        var repository = new OutboxRepository(context);

        var published = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = "ExamImport.ProcessRequested",
            AggregateId = "job-1",
            Payload = "{}",
            Status = OutboxMessageStatus.Published
        };

        var futureRetry = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = "ExamImport.ProcessRequested",
            AggregateId = "job-2",
            Payload = "{}",
            Status = OutboxMessageStatus.Pending,
            NextRetryAt = DateTime.UtcNow.AddMinutes(10)
        };

        var readyRetry = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = "ExamImport.ProcessRequested",
            AggregateId = "job-3",
            Payload = "{}",
            Status = OutboxMessageStatus.Pending,
            NextRetryAt = DateTime.UtcNow.AddMinutes(-1)
        };

        await context.OutboxMessages.AddRangeAsync(published, futureRetry, readyRetry);
        await context.SaveChangesAsync();

        var pending = await repository.GetPendingMessagesAsync();
        pending.Should().HaveCount(1);
        pending[0].Id.Should().Be(readyRetry.Id);
    }

    [Fact]
    public async Task UpdateAsync_UpdatesOutboxStatusToPublished()
    {
        await using var context = CreateDbContext();
        var repository = new OutboxRepository(context);

        var message = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = "ExamImport.ProcessRequested",
            AggregateId = "job-1",
            Payload = "{}",
            Status = OutboxMessageStatus.Pending
        };

        await context.OutboxMessages.AddAsync(message);
        await context.SaveChangesAsync();

        message.MarkAsPublished();
        await repository.UpdateAsync(message);

        var updated = await context.OutboxMessages.FindAsync(message.Id);
        updated!.Status.Should().Be(OutboxMessageStatus.Published);
        updated.PublishedAt.Should().NotBeNull();
    }
}
