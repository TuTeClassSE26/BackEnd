using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class TeacherSubscriptionSeederTests
{
    [Fact]
    public async Task SeedAsync_GrantsActiveMonthlyPlanToDemoTeacher()
    {
        await using var db = CreateDbContext();
        SeedPrerequisites(db);
        await db.SaveChangesAsync();

        var sut = CreateSut();
        var before = DateTime.UtcNow;
        await sut.SeedAsync(db, CancellationToken.None);

        var order = await db.Set<SubscriptionOrder>()
            .SingleAsync(o => o.SubscriptionOrderId == SeedConstants.SeedTeacherMonthlyOrderId);
        order.Status.Should().Be(SubscriptionOrderStatus.Paid);
        order.PlanCode.Should().Be(ServicePlanCode.Monthly);
        order.TeacherId.Should().Be(SeedConstants.TeacherProfileId);
        order.AmountVnd.Should().Be(SeedConstants.SeedTeacherMonthlyAmountVnd);
        order.DurationMonths.Should().Be(1);
        order.AllowsAi.Should().BeTrue();

        var period = await db.Set<TeacherSubscription>()
            .SingleAsync(s => s.TeacherSubscriptionId == SeedConstants.SeedTeacherMonthlySubscriptionId);
        period.PlanCode.Should().Be(ServicePlanCode.Monthly);
        period.AllowsAi.Should().BeTrue();
        period.StartsAt.Should().BeOnOrAfter(before);
        period.EndsAt.Should().BeAfter(DateTime.UtcNow);
        period.EndsAt.Should().BeCloseTo(period.StartsAt.AddMonths(1), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task SeedAsync_RunTwice_DoesNotDuplicateOrSlideActivePeriod()
    {
        await using var db = CreateDbContext();
        SeedPrerequisites(db);
        await db.SaveChangesAsync();

        var sut = CreateSut();
        await sut.SeedAsync(db, CancellationToken.None);
        var endsAt = (await db.Set<TeacherSubscription>().SingleAsync()).EndsAt;

        await sut.SeedAsync(db, CancellationToken.None);

        (await db.Set<SubscriptionOrder>().CountAsync()).Should().Be(1);
        (await db.Set<TeacherSubscription>().CountAsync()).Should().Be(1);
        (await db.Set<TeacherSubscription>().SingleAsync()).EndsAt.Should().Be(endsAt);
    }

    [Fact]
    public async Task SeedAsync_RenewsExpiredSeedPeriod()
    {
        await using var db = CreateDbContext();
        SeedPrerequisites(db);
        var expiredStart = DateTime.UtcNow.AddMonths(-2);
        db.Set<SubscriptionOrder>().Add(new SubscriptionOrder
        {
            SubscriptionOrderId = SeedConstants.SeedTeacherMonthlyOrderId,
            TeacherId = SeedConstants.TeacherProfileId,
            ServicePlanId = MonthlyPlanId,
            RequestId = SeedConstants.SeedTeacherMonthlyRequestId,
            OrderCode = SeedConstants.SeedTeacherMonthlyOrderCode,
            PlanCode = ServicePlanCode.Monthly,
            AmountVnd = SeedConstants.SeedTeacherMonthlyAmountVnd,
            DurationMonths = 1,
            AllowsAi = true,
            Status = SubscriptionOrderStatus.Paid,
            ExpiresAt = expiredStart,
            PaidAt = expiredStart,
            CreatedAt = expiredStart
        });
        db.Set<TeacherSubscription>().Add(new TeacherSubscription
        {
            TeacherSubscriptionId = SeedConstants.SeedTeacherMonthlySubscriptionId,
            TeacherId = SeedConstants.TeacherProfileId,
            SubscriptionOrderId = SeedConstants.SeedTeacherMonthlyOrderId,
            PlanCode = ServicePlanCode.Monthly,
            AllowsAi = true,
            StartsAt = expiredStart,
            EndsAt = expiredStart.AddMonths(1),
            CreatedAt = expiredStart
        });
        await db.SaveChangesAsync();

        await CreateSut().SeedAsync(db, CancellationToken.None);

        var period = await db.Set<TeacherSubscription>().SingleAsync();
        period.EndsAt.Should().BeAfter(DateTime.UtcNow);
        (await db.Set<TeacherSubscription>().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task SeedAsync_SkipsWhenDemoTeacherIsMissing()
    {
        await using var db = CreateDbContext();
        db.Set<ServicePlan>().Add(MonthlyPlan());
        await db.SaveChangesAsync();

        await CreateSut().SeedAsync(db, CancellationToken.None);

        (await db.Set<TeacherSubscription>().CountAsync()).Should().Be(0);
        (await db.Set<SubscriptionOrder>().CountAsync()).Should().Be(0);
    }

    private static readonly Guid MonthlyPlanId = Guid.Parse("99999999-0000-0000-0000-000000000002");

    private static TeacherSubscriptionSeeder CreateSut()
        => new(NullLogger<TeacherSubscriptionSeeder>.Instance);

    private static void SeedPrerequisites(ApplicationDbContext db)
    {
        db.TeacherProfiles.Add(new TeacherProfile
        {
            TeacherId = SeedConstants.TeacherProfileId,
            UserId = SeedConstants.TeacherUserId,
            CreatedAt = DateTime.UtcNow
        });
        db.Set<ServicePlan>().Add(MonthlyPlan());
    }

    private static ServicePlan MonthlyPlan() => new()
    {
        ServicePlanId = MonthlyPlanId,
        Code = ServicePlanCode.Monthly,
        Name = "Tháng",
        PriceVnd = 0,
        DurationMonths = 1,
        AllowsAi = true,
        IsAvailable = false,
        CreatedAt = DateTime.UtcNow
    };

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
