using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Subscriptions;
using TuteClass.Application.Services.Subscriptions.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace TuteClass.Application.UnitTests.Services.Subscriptions;

public sealed class SubscriptionHistoryTests
{
    [Fact]
    public async Task History_UsesEachOrdersStoredPeriodIncludingExpiredAndScheduledPeriods()
    {
        var teacherId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var old = new SubscriptionOrder { TeacherId = teacherId, Status = SubscriptionOrderStatus.Paid };
        var renewal = new SubscriptionOrder { TeacherId = teacherId, Status = SubscriptionOrderStatus.Paid };
        var cancelled = new SubscriptionOrder { TeacherId = teacherId, Status = SubscriptionOrderStatus.Cancelled };
        var oldPeriod = TeacherSubscription.Grant(old, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        oldPeriod.EndsAt = oldPeriod.StartsAt.AddMonths(1);
        var renewalPeriod = TeacherSubscription.Grant(renewal, new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        renewalPeriod.EndsAt = renewalPeriod.StartsAt.AddMonths(1);
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.AddRange(oldPeriod, renewalPeriod);
        await db.SaveChangesAsync();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Role = new Role { RoleName = "Teacher" }, TeacherProfile = new TeacherProfile { TeacherId = teacherId } });
        var orders = new Mock<ISubscriptionOrderRepository>();
        orders.Setup(x => x.ListAsync(teacherId, 0, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { old, renewal, cancelled });
        orders.Setup(x => x.GetAsync(old.SubscriptionOrderId, It.IsAny<CancellationToken>())).ReturnsAsync(old);
        var service = new SubscriptionPaymentService(Mock.Of<IServicePlanRepository>(), orders.Object,
            new TeacherSubscriptionRepository(db), users.Object, MockCurrentUser.CreateAuthenticated(userId).Object,
            Mock.Of<IUnitOfWork>(), Mock.Of<IDateTime>(), Mock.Of<IPaymentGateway>(),
            new CreateSubscriptionOrderValidator(), NullLogger<SubscriptionPaymentService>.Instance);

        var history = await service.ListAsync(1, 20, false, null, default);
        history[0].SubscriptionEndsAt.Should().Be(oldPeriod.EndsAt);
        history[1].SubscriptionStartsAt.Should().Be(renewalPeriod.StartsAt);
        history[1].SubscriptionEndsAt.Should().Be(renewalPeriod.EndsAt);
        history[2].SubscriptionEndsAt.Should().BeNull();
        var detail = await service.GetAsync(old.SubscriptionOrderId, default);
        detail.SubscriptionEndsAt.Should().Be(oldPeriod.EndsAt);
    }
}
