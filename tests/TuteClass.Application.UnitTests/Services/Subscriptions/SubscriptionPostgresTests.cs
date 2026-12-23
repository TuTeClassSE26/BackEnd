using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Models.Payments;
using TuteClass.Application.Services.Subscriptions;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Application.Services.Subscriptions.Validators;
using TuteClass.Application.UnitTests.Services.Assignments;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Subscriptions;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SKIP_POSTGRES_TESTS") == "1")
            Skip = "PostgreSQL integration tests explicitly disabled by SKIP_POSTGRES_TESTS=1.";
    }
}

public sealed class SubscriptionPostgresFixture : IAsyncLifetime
{
    public string Connection => Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_CONNECTION")
        ?? new NpgsqlConnectionStringBuilder(LocalIntegrationSettings.ApplicationConnection) { Database = "subscriptions_test" }.ConnectionString;
    public ApplicationDbContext Db() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(Connection, o => o.UseVector()).Options);
    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("SKIP_POSTGRES_TESTS") == "1") return;
        await using var db = Db();
        await PostgresMigrationGate.MigrateAsync(db);
        await new ServicePlanSeeder().SeedAsync(db, default);
    }
    public Task DisposeAsync() => Task.CompletedTask;
}

public sealed class SubscriptionPostgresTests(SubscriptionPostgresFixture fixture) : IClassFixture<SubscriptionPostgresFixture>
{
    private static readonly DateTime Now = new(2026, 9, 18, 8, 0, 0, DateTimeKind.Utc);
    private readonly Mock<IPaymentGateway> gateway = new();
    private record Teacher(Guid UserId, Guid TeacherId);

    private async Task<Teacher> SeedTeacher()
    {
        await using var db = fixture.Db();
        var role = await db.Roles.SingleAsync(x => x.RoleName == "Teacher");
        var user = new User { RoleId = role.RoleId, FullName = "Subscription test", Email = $"{Guid.NewGuid():N}@test.invalid", Provider = "Local", Status = "Active" };
        var teacher = new TeacherProfile { User = user };
        db.Add(teacher);
        await db.SaveChangesAsync();
        return new(user.UserId, teacher.TeacherId);
    }

    private IDateTime Clock() => Mock.Of<IDateTime>(x => x.UtcNow == Now);
    private SubscriptionPaymentService Payments(ApplicationDbContext db, Guid userId)
        => new(new ServicePlanRepository(db), new SubscriptionOrderRepository(db), new TeacherSubscriptionRepository(db),
            new UserRepository(db), MockCurrentUser.CreateAuthenticated(userId).Object, db, Clock(), gateway.Object,
            new CreateSubscriptionOrderValidator(), NullLogger<SubscriptionPaymentService>.Instance);
    private SubscriptionService Subscriptions(ApplicationDbContext db, Guid userId)
        => new(new ServicePlanRepository(db), new TeacherSubscriptionRepository(db), new UserRepository(db),
            MockCurrentUser.CreateAuthenticated(userId).Object, Clock(), db, new UpdateServicePlanValidator());

    private async Task<SubscriptionOrder> SeedOrder(Teacher teacher, ServicePlanCode code = ServicePlanCode.Monthly)
    {
        await using var db = fixture.Db();
        var plan = await db.Set<ServicePlan>().SingleAsync(x => x.Code == code);
        var order = new SubscriptionOrder { TeacherId = teacher.TeacherId, ServicePlanId = plan.ServicePlanId,
            RequestId = Guid.NewGuid(), OrderCode = await new SubscriptionOrderRepository(db).NextOrderCodeAsync(default),
            PlanCode = code, AmountVnd = 100000, DurationMonths = plan.DurationMonths, AllowsAi = true, ExpiresAt = Now.AddMinutes(15) };
        db.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    private PaymentLinkResult Paid(SubscriptionOrder order, long? amount = null, DateTime? paidAt = null)
        => new(order.OrderCode, $"link-{order.OrderCode}", "PAID", order.AmountVnd, amount ?? order.AmountVnd, null,
            [new($"ref-{order.OrderCode}", amount ?? order.AmountVnd, "VND", paidAt ?? Now)]);

    private void ReturnLink(SubscriptionOrder order, PaymentLinkResult link)
        => gateway.Setup(x => x.GetAsync(order.OrderCode, It.IsAny<CancellationToken>())).ReturnsAsync(link);

    [PostgresFact]
    public async Task DuplicateConcurrentConfirmations_GrantExactlyOnce()
    {
        var teacher = await SeedTeacher();
        var order = await SeedOrder(teacher);
        ReturnLink(order, Paid(order));
        async Task Confirm()
        {
            await using var db = fixture.Db();
            var result = await Payments(db, teacher.UserId).RefreshAsync(order.SubscriptionOrderId, false, default);
            result.Status.Should().Be("Paid");
            result.Payments.Should().ContainSingle();
        }
        await Task.WhenAll(Confirm(), Confirm());
        await Confirm();
        await using var check = fixture.Db();
        (await check.Set<TeacherSubscription>().CountAsync(x => x.SubscriptionOrderId == order.SubscriptionOrderId)).Should().Be(1);
        (await check.Set<SubscriptionPayment>().CountAsync(x => x.SubscriptionOrderId == order.SubscriptionOrderId)).Should().Be(1);
    }

    [PostgresFact]
    public async Task ConcurrentDistinctPurchases_QueueWithoutOverlappingPeriods()
    {
        var teacher = await SeedTeacher();
        var monthly = await SeedOrder(teacher);
        var yearly = await SeedOrder(teacher, ServicePlanCode.Yearly);
        ReturnLink(monthly, Paid(monthly)); ReturnLink(yearly, Paid(yearly));
        async Task Confirm(SubscriptionOrder order)
        {
            await using var db = fixture.Db();
            await Payments(db, teacher.UserId).RefreshAsync(order.SubscriptionOrderId, false, default);
        }
        await Task.WhenAll(Confirm(monthly), Confirm(yearly));
        await using var check = fixture.Db();
        var periods = await check.Set<TeacherSubscription>().Where(x => x.TeacherId == teacher.TeacherId).OrderBy(x => x.StartsAt).ToListAsync();
        periods.Should().HaveCount(2);
        periods[0].StartsAt.Should().Be(Now);
        periods[1].StartsAt.Should().Be(periods[0].EndsAt);
        periods[1].EndsAt.Should().Be(Now.AddMonths(13));
    }

    [PostgresFact]
    public async Task WrongAmountAndLatePayments_AreRecordedWithoutGrant()
    {
        foreach (var late in new[] { false, true })
        {
            var teacher = await SeedTeacher(); var order = await SeedOrder(teacher);
            ReturnLink(order, late ? Paid(order, paidAt: order.ExpiresAt.AddMinutes(1)) : Paid(order, amount: 50000));
            await using var db = fixture.Db();
            var result = await Payments(db, teacher.UserId).RefreshAsync(order.SubscriptionOrderId, false, default);
            result.Status.Should().Be("NeedsReview");
            (await db.Set<TeacherSubscription>().AnyAsync(x => x.SubscriptionOrderId == order.SubscriptionOrderId)).Should().BeFalse();
            (await db.Set<SubscriptionPayment>().CountAsync(x => x.SubscriptionOrderId == order.SubscriptionOrderId)).Should().Be(1);
        }
    }

    [PostgresFact]
    public async Task FreeAndExpiredSubscriptions_DenyAi_ActiveAllowsIt()
    {
        var teacher = await SeedTeacher(); var order = await SeedOrder(teacher);
        await using var db = fixture.Db();
        var service = Subscriptions(db, teacher.UserId);
        (await service.GetMineAsync(default)).PlanCode.Should().Be("Free");
        await service.Invoking(x => x.RequireAiAsync(teacher.TeacherId, default)).Should().ThrowAsync<ForbiddenException>();
        var period = TeacherSubscription.Grant(order, Now.AddMonths(-1));
        db.Add(period); await db.SaveChangesAsync();
        await service.Invoking(x => x.RequireAiAsync(teacher.TeacherId, default)).Should().ThrowAsync<ForbiddenException>();
        period.StartsAt = Now; period.EndsAt = Now.AddMonths(1); await db.SaveChangesAsync();
        await service.RequireAiAsync(teacher.TeacherId, default);
    }

    [PostgresFact]
    public async Task OtherTeacher_CannotReadRefreshOrCancelOrder()
    {
        var owner = await SeedTeacher(); var other = await SeedTeacher(); var order = await SeedOrder(owner);
        await using var db = fixture.Db(); var service = Payments(db, other.UserId);
        await service.Invoking(x => x.GetAsync(order.SubscriptionOrderId, default)).Should().ThrowAsync<ForbiddenException>();
        await service.Invoking(x => x.RefreshAsync(order.SubscriptionOrderId, false, default)).Should().ThrowAsync<ForbiddenException>();
        await service.Invoking(x => x.CancelAsync(order.SubscriptionOrderId, default)).Should().ThrowAsync<ForbiddenException>();
        gateway.VerifyNoOtherCalls();
    }

    [PostgresFact]
    public async Task CancelledOrder_ConfirmedBankTransferStillGrantsOnce()
    {
        var teacher = await SeedTeacher(); var order = await SeedOrder(teacher);
        await using var db = fixture.Db();
        var row = await db.Set<SubscriptionOrder>().SingleAsync(x => x.SubscriptionOrderId == order.SubscriptionOrderId);
        row.Status = SubscriptionOrderStatus.Cancelled; await db.SaveChangesAsync();
        ReturnLink(order, Paid(order));
        (await Payments(db, teacher.UserId).RefreshAsync(order.SubscriptionOrderId, false, default)).Status.Should().Be("Paid");
    }

    [PostgresFact]
    public async Task Create_RetryUsesSameOrderAndPriceSnapshot()
    {
        var teacher = await SeedTeacher();
        await using var setup = fixture.Db();
        var plan = await setup.Set<ServicePlan>().SingleAsync(x => x.Code == ServicePlanCode.Monthly);
        plan.PriceVnd = 100000; plan.IsAvailable = true; await setup.SaveChangesAsync();
        gateway.SetupGet(x => x.IsEnabled).Returns(true);
        gateway.Setup(x => x.GetAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync((PaymentLinkResult?)null);
        gateway.Setup(x => x.CreateAsync(It.IsAny<PaymentLinkInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentLinkInput i, CancellationToken _) => new PaymentLinkResult(i.OrderCode, $"link-{i.OrderCode}", "PENDING", i.AmountVnd, 0, "https://pay.payos.vn/test", []));
        var input = new CreateSubscriptionOrderInput(ServicePlanCode.Monthly, Guid.NewGuid());
        OrderDto first;
        await using (var db = fixture.Db()) first = await Payments(db, teacher.UserId).CreateAsync(input, default);
        plan.PriceVnd = 200000; await setup.SaveChangesAsync();
        await using (var db = fixture.Db())
        {
            var retry = await Payments(db, teacher.UserId).CreateAsync(input, default);
            retry.OrderId.Should().Be(first.OrderId); retry.AmountVnd.Should().Be(100000);
        }
        gateway.Verify(x => x.CreateAsync(It.IsAny<PaymentLinkInput>(), It.IsAny<CancellationToken>()), Times.Once);
        await new ServicePlanSeeder().SeedAsync(setup, default);
        await setup.Entry(plan).ReloadAsync(); plan.PriceVnd.Should().Be(200000);
    }

    [PostgresFact]
    public async Task Seed_UpgradesUntouchedLegacyDefaults_ButKeepsAdminConfiguredPlans()
    {
        await using (var setup = fixture.Db())
        {
            var monthly = await setup.Set<ServicePlan>().SingleAsync(x => x.Code == ServicePlanCode.Monthly);
            var yearly = await setup.Set<ServicePlan>().SingleAsync(x => x.Code == ServicePlanCode.Yearly);
            monthly.PriceVnd = 0; monthly.IsAvailable = false;   // legacy default, never touched by an admin
            yearly.PriceVnd = 500000; yearly.IsAvailable = false;  // admin set a price but has not opened it for sale
            await setup.SaveChangesAsync();
            await new ServicePlanSeeder().SeedAsync(setup, default);
        }
        await using var check = fixture.Db();
        var plans = await check.Set<ServicePlan>().AsNoTracking().ToDictionaryAsync(x => x.Code);
        plans[ServicePlanCode.Monthly].PriceVnd.Should().Be(299000);
        plans[ServicePlanCode.Monthly].IsAvailable.Should().BeTrue();
        plans[ServicePlanCode.Yearly].PriceVnd.Should().Be(500000);
        plans[ServicePlanCode.Yearly].IsAvailable.Should().BeFalse();

        await using (var reset = fixture.Db())
        {
            var yearly = await reset.Set<ServicePlan>().SingleAsync(x => x.Code == ServicePlanCode.Yearly);
            yearly.PriceVnd = 0; yearly.IsAvailable = false;
            await reset.SaveChangesAsync();
            await new ServicePlanSeeder().SeedAsync(reset, default);
        }
        await using var final = fixture.Db();
        var upgraded = await final.Set<ServicePlan>().AsNoTracking().SingleAsync(x => x.Code == ServicePlanCode.Yearly);
        upgraded.PriceVnd.Should().Be(2999000);
        upgraded.IsAvailable.Should().BeTrue();
    }

    [PostgresFact]
    public async Task CreateTimeout_RecoversExistingProviderLinkWithoutAnotherOrder()
    {
        var teacher = await SeedTeacher();
        await using (var db = fixture.Db())
        {
            var plan = await db.Set<ServicePlan>().SingleAsync(x => x.Code == ServicePlanCode.Yearly);
            plan.PriceVnd = 100000; plan.IsAvailable = true; await db.SaveChangesAsync();
        }
        gateway.SetupGet(x => x.IsEnabled).Returns(true);
        gateway.Setup(x => x.GetAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync((PaymentLinkResult?)null);
        gateway.Setup(x => x.CreateAsync(It.IsAny<PaymentLinkInput>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());
        var input = new CreateSubscriptionOrderInput(ServicePlanCode.Yearly, Guid.NewGuid());
        await using (var db = fixture.Db())
            await Payments(db, teacher.UserId).Invoking(x => x.CreateAsync(input, default)).Should().ThrowAsync<TimeoutException>();
        SubscriptionOrder order;
        await using (var db = fixture.Db()) order = await db.Set<SubscriptionOrder>().SingleAsync(x => x.TeacherId == teacher.TeacherId);
        ReturnLink(order, new(order.OrderCode, $"recovered-{order.OrderCode}", "PENDING", order.AmountVnd, 0, "https://pay.payos.vn/recovered", []));
        await using (var db = fixture.Db())
        {
            var recovered = await Payments(db, teacher.UserId).CreateAsync(input, default);
            recovered.OrderId.Should().Be(order.SubscriptionOrderId);
            recovered.CheckoutUrl.Should().Be("https://pay.payos.vn/recovered");
            (await db.Set<SubscriptionOrder>().CountAsync(x => x.TeacherId == teacher.TeacherId)).Should().Be(1);
        }
        gateway.Verify(x => x.CreateAsync(It.IsAny<PaymentLinkInput>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [PostgresFact]
    public async Task CancelPending_DoesNotGrant_AndCannotCancelPaid()
    {
        var teacher = await SeedTeacher(); var order = await SeedOrder(teacher);
        var pending = new PaymentLinkResult(order.OrderCode, $"cancel-{order.OrderCode}", "PENDING", order.AmountVnd, 0, null, []);
        ReturnLink(order, pending);
        gateway.Setup(x => x.CancelAsync(order.OrderCode, It.IsAny<CancellationToken>())).ReturnsAsync(pending with { Status = "CANCELLED" });
        await using (var db = fixture.Db())
        {
            (await Payments(db, teacher.UserId).CancelAsync(order.SubscriptionOrderId, default)).Status.Should().Be("Cancelled");
            (await db.Set<TeacherSubscription>().AnyAsync(x => x.TeacherId == teacher.TeacherId)).Should().BeFalse();
        }
        ReturnLink(order, Paid(order) with { PaymentLinkId = pending.PaymentLinkId });
        await using (var db = fixture.Db())
        {
            var service = Payments(db, teacher.UserId);
            await service.RefreshAsync(order.SubscriptionOrderId, false, default);
            await service.Invoking(x => x.CancelAsync(order.SubscriptionOrderId, default)).Should().ThrowAsync<ConflictException>();
        }
    }

    [PostgresFact]
    public async Task RepeatedWebhook_UsesIdempotentGrant()
    {
        var teacher = await SeedTeacher(); var order = await SeedOrder(teacher);
        ReturnLink(order, Paid(order));
        gateway.SetupGet(x => x.IsEnabled).Returns(true);
        gateway.Setup(x => x.VerifyWebhookAsync("verified-payload", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VerifiedPaymentWebhook(order.OrderCode, $"link-{order.OrderCode}", true));
        await using (var db = fixture.Db()) await Payments(db, teacher.UserId).HandleWebhookAsync("verified-payload", default);
        await using (var db = fixture.Db()) await Payments(db, teacher.UserId).HandleWebhookAsync("verified-payload", default);
        await using (var db = fixture.Db())
            (await db.Set<TeacherSubscription>().CountAsync(x => x.SubscriptionOrderId == order.SubscriptionOrderId)).Should().Be(1);
    }

    [PostgresFact]
    public async Task ExpiredUncreatedOrder_CanBeReconciledWithoutGrant()
    {
        var teacher = await SeedTeacher(); var order = await SeedOrder(teacher);
        await using var db = fixture.Db();
        var row = await db.Set<SubscriptionOrder>().SingleAsync(x => x.SubscriptionOrderId == order.SubscriptionOrderId);
        row.ExpiresAt = Now.AddMinutes(-1); await db.SaveChangesAsync();
        gateway.Setup(x => x.GetAsync(order.OrderCode, It.IsAny<CancellationToken>())).ReturnsAsync((PaymentLinkResult?)null);
        (await Payments(db, teacher.UserId).RefreshAsync(order.SubscriptionOrderId, false, default)).Status.Should().Be("Expired");
        (await db.Set<TeacherSubscription>().AnyAsync(x => x.TeacherId == teacher.TeacherId)).Should().BeFalse();
    }
}
