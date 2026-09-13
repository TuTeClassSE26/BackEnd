using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Notifications;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Notifications.Outbox;

public sealed class NotificationOutboxClaimTests
{
    [Fact]
    public async Task SecondClaimDoesNotStealInMemoryRowsStillLeased()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApplicationDbContext(options);
        db.NotificationOutbox.Add(new NotificationOutbox
        {
            EventType = NotificationEventTypes.ScheduleCreated,
            OperationKey = "op-1",
            RecipientUserIdsJson = "[]",
            PayloadJson = "{}",
            Status = NotificationOutboxStatus.Pending,
            OccurredAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var repo = new NotificationOutboxRepository(db);
        var firstClaim = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var first = await repo.ClaimDueAsync(firstClaim, now, now.AddSeconds(60), 20);
        first.Should().HaveCount(1);

        var second = await repo.ClaimDueAsync(Guid.NewGuid(), now, now.AddSeconds(60), 20);
        second.Should().BeEmpty();
    }
}
