using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Models.Payments;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Application.Services.Subscriptions;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Application.Services.Subscriptions.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;
using TuteClass.Infrastructure.Repositories;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace TuteClass.Application.UnitTests.Services.Subscriptions;

/// <summary>Own database, because these tests change plan prices and would race the other subscription tests.</summary>
public sealed class SubscriptionLifecycleFixture : IAsyncLifetime
{
    public string Connection => Environment.GetEnvironmentVariable("SUBSCRIPTION_LIFECYCLE_CONNECTION")
        ?? new NpgsqlConnectionStringBuilder(LocalIntegrationSettings.ApplicationConnection) { Database = "subscriptions_lifecycle_test" }.ConnectionString;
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

/// <summary>
/// Whole life of a teacher's plan against a real PostgreSQL, with a controllable clock and a fake PayOS:
/// first purchase, renewal, upgrade, expiry, re-purchase, price changes, extra credit packs.
/// </summary>
public sealed class SubscriptionLifecycleTests(SubscriptionLifecycleFixture fixture) : IClassFixture<SubscriptionLifecycleFixture>
{
    private DateTime now = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
    private readonly Dictionary<long, PaymentLinkResult> links = [];
    private readonly Mock<IPaymentGateway> gateway = new();
    private record Teacher(Guid UserId, Guid TeacherId);

    private async Task<Teacher> NewTeacher(int monthly = 99_000, int yearly = 990_000, int pack = 49_000, bool onSale = true)
    {
        await using var db = fixture.Db();
        foreach (var (code, price, quota) in new[] { (ServicePlanCode.Monthly, monthly, 20_000), (ServicePlanCode.Yearly, yearly, 240_000), (ServicePlanCode.CreditPack, pack, 5_000) })
        {
            var plan = await db.Set<ServicePlan>().SingleAsync(x => x.Code == code);
            plan.PriceVnd = price; plan.IsAvailable = onSale && price > 0; plan.AiCreditQuota = quota;
        }
        var role = await db.Roles.SingleAsync(x => x.RoleName == "Teacher");
        var user = new User { RoleId = role.RoleId, FullName = "Lifecycle", Email = $"{Guid.NewGuid():N}@test.invalid", Provider = "Local", Status = "Active" };
        var teacher = new TeacherProfile { User = user };
        db.Add(teacher);
        await db.SaveChangesAsync();
        gateway.SetupGet(x => x.IsEnabled).Returns(true);
        gateway.Setup(x => x.GetAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync((long code, CancellationToken _) => links.GetValueOrDefault(code));
        gateway.Setup(x => x.CreateAsync(It.IsAny<PaymentLinkInput>(), It.IsAny<CancellationToken>())).ReturnsAsync((PaymentLinkInput i, CancellationToken _) =>
            links[i.OrderCode] = new(i.OrderCode, $"link-{i.OrderCode}", "PENDING", i.AmountVnd, 0, "https://pay.payos.vn/web/x", []));
        gateway.Setup(x => x.CancelAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync((long code, CancellationToken _) =>
            links[code] = links[code] with { Status = "CANCELLED" });
        return new(user.UserId, teacher.TeacherId);
    }


    private IDateTime Clock() { var m = new Mock<IDateTime>(); m.SetupGet(x => x.UtcNow).Returns(() => now); return m.Object; }
    private SubscriptionPaymentService Payments(ApplicationDbContext db, Teacher t) => new(new ServicePlanRepository(db), new SubscriptionOrderRepository(db),
        new TeacherSubscriptionRepository(db), new UserRepository(db), MockCurrentUser.CreateAuthenticated(t.UserId).Object, db, Clock(), gateway.Object,
        new CreateSubscriptionOrderValidator(), NullLogger<SubscriptionPaymentService>.Instance);
    private SubscriptionService Plans(ApplicationDbContext db, Teacher t) => new(new ServicePlanRepository(db), new TeacherSubscriptionRepository(db),
        new UserRepository(db), MockCurrentUser.CreateAuthenticated(t.UserId).Object, Clock(), db, new UpdateServicePlanValidator());
    private AiCreditService Credits(ApplicationDbContext db, Teacher t) => new(new AiCreditRepository(db), new TeacherSubscriptionRepository(db), db,
        MockCurrentUser.CreateAuthenticated(t.UserId).Object, Clock(), MsOptions.Create(new AiCreditOptions()), NullLogger<AiCreditService>.Instance);

    /// <summary>Teacher starts checkout: the order exists and waits for payment.</summary>
    private async Task<OrderDto> Checkout(Teacher t, ServicePlanCode code, Guid? requestId = null)
    {
        await using var db = fixture.Db();
        return await Payments(db, t).CreateAsync(new(code, requestId ?? Guid.NewGuid()), default);
    }

    /// <summary>The bank confirms the payment; the teacher (or a webhook) refreshes the order.</summary>
    private async Task<OrderDto> Pay(Teacher t, OrderDto order, DateTime? paidAt = null, long? amount = null)
    {
        var paid = amount ?? order.AmountVnd;
        links[order.OrderCode] = links[order.OrderCode] with { Status = "PAID", AmountPaid = paid, Transactions = [new($"ref-{order.OrderCode}", paid, "VND", paidAt ?? now)] };
        await using var db = fixture.Db();
        return await Payments(db, t).RefreshAsync(order.OrderId, false, default);
    }

    private async Task<OrderDto> Buy(Teacher t, ServicePlanCode code) => await Pay(t, await Checkout(t, code));
    private async Task<MySubscriptionDto> Me(Teacher t) { await using var db = fixture.Db(); return await Plans(db, t).GetMineAsync(default); }
    private async Task<AiCreditBalanceDto?> Balance(Teacher t) { await using var db = fixture.Db(); return await Credits(db, t).GetBalanceAsync(t.TeacherId, default); }
    private async Task<Exception?> TryAi(Teacher t, int credits = 100)
    {
        await using var db = fixture.Db();
        try { await Credits(db, t).EnsureAvailableAsync(t.TeacherId, credits, default); return null; } catch (Exception e) { return e; }
    }
    private async Task<List<TeacherSubscription>> Periods(Teacher t)
    {
        await using var db = fixture.Db();
        return await db.Set<TeacherSubscription>().Where(x => x.TeacherId == t.TeacherId).OrderBy(x => x.StartsAt).ToListAsync();
    }

    // ---------- 1. Chưa có gói ----------

    [PostgresFact]
    public async Task Free_Teacher_HasNoAi_CannotBuyPack_CanBuyPlan()
    {
        var t = await NewTeacher();
        (await Me(t)).Should().Match<MySubscriptionDto>(x => x.PlanCode == "Free" && !x.AllowsAi && x.EndsAt == null);
        (await Balance(t)).Should().BeNull();
        (await TryAi(t)).Should().BeOfType<ForbiddenException>();

        var act = () => Checkout(t, ServicePlanCode.CreditPack);
        (await act.Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be("NO_ACTIVE_PLAN");
        await Checkout(t, ServicePlanCode.Monthly); // plans are still purchasable
    }

    [PostgresFact]
    public async Task PlanNotOnSale_OrZeroPrice_CannotBeBought()
    {
        var t = await NewTeacher(onSale: false);
        foreach (var code in new[] { ServicePlanCode.Monthly, ServicePlanCode.Yearly, ServicePlanCode.CreditPack })
            await ((Func<Task>)(() => Checkout(t, code))).Should().ThrowAsync<BadRequestException>(code.ToString());
        var free = () => Checkout(t, ServicePlanCode.Free);
        await free.Should().ThrowAsync<Exception>();
    }

    // ---------- 2. Mua lần đầu / gia hạn / nâng cấp ----------

    [PostgresFact]
    public async Task FirstPurchase_StartsNow_LastsOneMonth_GivesPlanCredits()
    {
        var t = await NewTeacher();
        var order = await Buy(t, ServicePlanCode.Monthly);
        order.Status.Should().Be("Paid");
        order.SubscriptionStartsAt.Should().Be(now);
        order.SubscriptionEndsAt.Should().Be(now.AddMonths(1));
        (await Me(t)).Should().Match<MySubscriptionDto>(x => x.PlanCode == "Monthly" && x.AllowsAi && x.EndsAt == now.AddMonths(1) && x.Scheduled.Count == 0);
        var balance = await Balance(t);
        balance!.Limit.Should().Be(20_000); balance.Available.Should().Be(20_000);
        (await TryAi(t)).Should().BeNull();
    }

    [PostgresFact]
    public async Task Renew_WhileActive_QueuesAfterCurrentPeriod_AndDoesNotCutItShort()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        now = now.AddDays(10);
        var renewal = await Buy(t, ServicePlanCode.Monthly);
        renewal.SubscriptionStartsAt.Should().Be(new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc), "renewal continues from the end of the running period");
        renewal.SubscriptionEndsAt.Should().Be(new DateTime(2027, 2, 1, 8, 0, 0, DateTimeKind.Utc));
        var me = await Me(t);
        me.EndsAt.Should().Be(new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc));
        me.Scheduled.Should().ContainSingle().Which.PlanCode.Should().Be("Monthly");
        (await Balance(t))!.Limit.Should().Be(20_000, "the queued period's credits are not usable yet");
    }

    [PostgresFact]
    public async Task Renewal_TakesOver_AtTheBoundary_WithFreshCredits_AndLeftoverIsLost()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        await Buy(t, ServicePlanCode.Monthly);
        await using (var db = fixture.Db())
        {
            var first = await db.Set<TeacherSubscription>().OrderBy(x => x.StartsAt).FirstAsync(x => x.TeacherId == t.TeacherId);
            first.AiCreditsUsed = 15_000; await db.SaveChangesAsync();
        }
        (await Balance(t))!.Available.Should().Be(5_000);

        now = new DateTime(2027, 1, 1, 7, 59, 59, DateTimeKind.Utc);
        (await Me(t)).Scheduled.Should().HaveCount(1, "one second before the boundary the first period still runs");
        (await Balance(t))!.Available.Should().Be(5_000);

        now = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var me = await Me(t);
        me.PlanCode.Should().Be("Monthly"); me.AllowsAi.Should().BeTrue(); me.Scheduled.Should().BeEmpty();
        var balance = await Balance(t);
        balance!.Limit.Should().Be(20_000); balance.Available.Should().Be(20_000, "credits do not roll over, the new period starts fresh");
        (await TryAi(t, 20_000)).Should().BeNull();
    }

    [PostgresFact]
    public async Task BuyYearly_WhileMonthlyActive_QueuesTwelveMonthsAfterIt()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        now = now.AddDays(5);
        var yearly = await Buy(t, ServicePlanCode.Yearly);
        yearly.SubscriptionStartsAt.Should().Be(new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc));
        yearly.SubscriptionEndsAt.Should().Be(new DateTime(2028, 1, 1, 8, 0, 0, DateTimeKind.Utc));
        (await Me(t)).PlanCode.Should().Be("Monthly", "upgrading does not replace the paid period, it follows it");
        now = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        (await Me(t)).PlanCode.Should().Be("Yearly");
        (await Balance(t))!.Limit.Should().Be(240_000);
    }

    [PostgresFact]
    public async Task ThreePurchasesInARow_FormOneGaplessChain()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly); await Buy(t, ServicePlanCode.Monthly); await Buy(t, ServicePlanCode.Yearly);
        var p = await Periods(t);
        p.Should().HaveCount(3);
        p[1].StartsAt.Should().Be(p[0].EndsAt); p[2].StartsAt.Should().Be(p[1].EndsAt);
        p[2].EndsAt.Should().Be(now.AddMonths(14));
    }

    [PostgresFact]
    public async Task MonthEndPurchase_ClampsToLastDayOfNextMonth()
    {
        var t = await NewTeacher();
        now = new DateTime(2027, 1, 31, 8, 0, 0, DateTimeKind.Utc);
        (await Buy(t, ServicePlanCode.Monthly)).SubscriptionEndsAt.Should().Be(new DateTime(2027, 2, 28, 8, 0, 0, DateTimeKind.Utc));
    }

    // ---------- 3. Hết hạn ----------

    [PostgresFact]
    public async Task AfterExpiry_AiIsDenied_BalanceDisappears_PlanFallsBackToFree()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        now = now.AddMonths(1).AddSeconds(-1);
        (await TryAi(t)).Should().BeNull("one second before the end it still works");
        now = now.AddSeconds(1);
        (await Me(t)).Should().Match<MySubscriptionDto>(x => x.PlanCode == "Free" && !x.AllowsAi && x.EndsAt == null);
        (await Balance(t)).Should().BeNull();
        var denied = await TryAi(t);
        denied.Should().BeOfType<ForbiddenException>().Which.Message.Should().Contain("gói Tháng hoặc Năm");
        await using var db = fixture.Db();
        await Plans(db, t).Invoking(x => x.RequireAiAsync(t.TeacherId, default)).Should().ThrowAsync<ForbiddenException>();
    }

    [PostgresFact]
    public async Task BuyingAfterExpiry_StartsNow_NotInThePast_AndAiWorksAgain()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        now = now.AddMonths(3);
        (await TryAi(t)).Should().BeOfType<ForbiddenException>();
        var again = await Buy(t, ServicePlanCode.Monthly);
        again.SubscriptionStartsAt.Should().Be(now);
        again.SubscriptionEndsAt.Should().Be(now.AddMonths(1));
        (await TryAi(t)).Should().BeNull();
        (await Balance(t))!.Available.Should().Be(20_000);
    }

    [PostgresFact]
    public async Task HoldTakenBeforeExpiry_StillSettlesAgainstItsOwnPeriod()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        now = now.AddMonths(1).AddMinutes(-1);
        Guid hold;
        await using (var db = fixture.Db()) hold = await Credits(db, t).ReserveAsync(t.TeacherId, AiFeatures.QuestionEdit, 1, null, default);
        (await Balance(t))!.Reserved.Should().BeGreaterThan(0);
        now = now.AddMinutes(5); // plan ended while the job was running
        await using (var db = fixture.Db()) await Credits(db, t).ReleaseAsync(hold, AiUsage.None, default);
        var period = (await Periods(t)).Single();
        period.AiCreditsReserved.Should().Be(0, "the hold is returned to the period it was taken from");
    }

    // ---------- 4. Hết điểm giữa kỳ và mua lẻ ----------

    [PostgresFact]
    public async Task OutOfCredits_BlocksAi_UntilExtraPackIsBought_ThenPackDiesWithThePeriod()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        await using (var db = fixture.Db())
        {
            var period = await db.Set<TeacherSubscription>().SingleAsync(x => x.TeacherId == t.TeacherId);
            period.AiCreditsUsed = 19_950; await db.SaveChangesAsync();
        }
        var blocked = await TryAi(t, 1_500);
        blocked.Should().BeOfType<ConflictException>().Which.Code.Should().Be(AiCreditService.InsufficientCode);

        var pack = await Buy(t, ServicePlanCode.CreditPack);
        pack.Status.Should().Be("Paid");
        (await Periods(t)).Should().ContainSingle("a pack never creates a period");
        (await Balance(t))!.Limit.Should().Be(25_000);
        (await TryAi(t, 1_500)).Should().BeNull();

        now = now.AddMonths(1);
        (await Balance(t)).Should().BeNull("after expiry the extra credits are gone with the plan");
        await Buy(t, ServicePlanCode.Monthly);
        (await Balance(t))!.Limit.Should().Be(20_000, "the new period does not inherit the pack");
    }

    [PostgresFact]
    public async Task Pack_GoesToTheRunningPeriod_NotTheQueuedRenewal()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly); await Buy(t, ServicePlanCode.Monthly);
        await Buy(t, ServicePlanCode.CreditPack);
        var p = await Periods(t);
        p[0].AiCreditLimit.Should().Be(25_000); p[1].AiCreditLimit.Should().Be(20_000);
    }

    [PostgresFact]
    public async Task Pack_BoughtTwice_AddsTwice()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        await Buy(t, ServicePlanCode.CreditPack); await Buy(t, ServicePlanCode.CreditPack);
        (await Balance(t))!.Limit.Should().Be(30_000);
    }

    [PostgresFact]
    public async Task PackBoughtOnYearly_AddsToYearlyPeriod()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Yearly);
        await Buy(t, ServicePlanCode.CreditPack);
        (await Balance(t))!.Limit.Should().Be(245_000);
    }

    [PostgresFact]
    public async Task PackPaidAfterThePlanEnded_GoesToReview_AndGrantsNothing()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        now = now.AddMonths(1).AddMinutes(-5);
        var pack = await Checkout(t, ServicePlanCode.CreditPack);   // plan still running when ordering
        now = now.AddMinutes(10);                                   // plan ended, but the 15-minute order is still payable
        var result = await Pay(t, pack);
        result.Status.Should().Be("NeedsReview");
        result.ReviewReason.Should().Be("NO_ACTIVE_PLAN");
        (await Periods(t)).Single().AiCreditLimit.Should().Be(20_000);
    }

    // ---------- 5. Đơn hàng ----------

    [PostgresFact]
    public async Task OnlyOneOpenOrder_UntilItIsCancelled()
    {
        var t = await NewTeacher();
        var first = await Checkout(t, ServicePlanCode.Monthly);
        first.Status.Should().Be("Pending"); first.CheckoutUrl.Should().StartWith("https://pay.payos.vn");
        foreach (var code in new[] { ServicePlanCode.Yearly, ServicePlanCode.Monthly })
            (await ((Func<Task>)(() => Checkout(t, code))).Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be("OPEN_SUBSCRIPTION_ORDER");
        await using (var db = fixture.Db()) (await Payments(db, t).CancelAsync(first.OrderId, default)).Status.Should().Be("Cancelled");
        (await Checkout(t, ServicePlanCode.Yearly)).Status.Should().Be("Pending");
    }

    [PostgresFact]
    public async Task OpenPlanOrder_AlsoBlocksBuyingAPack()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        await Checkout(t, ServicePlanCode.Monthly);
        (await ((Func<Task>)(() => Checkout(t, ServicePlanCode.CreditPack))).Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be("OPEN_SUBSCRIPTION_ORDER");
    }

    [PostgresFact]
    public async Task UnpaidOrder_Expires_ThenTeacherCanOrderAgain_NothingGranted()
    {
        var t = await NewTeacher();
        var order = await Checkout(t, ServicePlanCode.Monthly);
        now = now.AddMinutes(16);
        links[order.OrderCode] = links[order.OrderCode] with { Status = "EXPIRED" };
        await using (var db = fixture.Db()) (await Payments(db, t).RefreshAsync(order.OrderId, false, default)).Status.Should().Be("Expired");
        (await Periods(t)).Should().BeEmpty();
        (await Checkout(t, ServicePlanCode.Monthly)).Status.Should().Be("Pending");
    }

    [PostgresFact]
    public async Task SameRequestId_ReturnsTheSameOrder_NoDoubleCharge()
    {
        var t = await NewTeacher();
        var request = Guid.NewGuid();
        var a = await Checkout(t, ServicePlanCode.Monthly, request);
        var b = await Checkout(t, ServicePlanCode.Monthly, request);
        b.OrderId.Should().Be(a.OrderId);
        await ((Func<Task>)(() => Checkout(t, ServicePlanCode.Yearly, request))).Should().ThrowAsync<ConflictException>();
    }

    [PostgresFact]
    public async Task LatePayment_AndWrongAmount_GrantNothing_UntilAdminDecides()
    {
        var t = await NewTeacher();
        var late = await Checkout(t, ServicePlanCode.Monthly);
        now = now.AddMinutes(30);
        (await Pay(t, late, paidAt: now)).Status.Should().Be("NeedsReview");
        (await Periods(t)).Should().BeEmpty();
        (await TryAi(t)).Should().BeOfType<ForbiddenException>("money in review does not unlock AI by itself");

        var t2 = await NewTeacher();
        var wrong = await Checkout(t2, ServicePlanCode.Monthly);
        (await Pay(t2, wrong, amount: wrong.AmountVnd - 1)).Status.Should().Be("NeedsReview");
        (await Periods(t2)).Should().BeEmpty();
    }

    // ---------- 6. Giá ----------

    [PostgresFact]
    public async Task PriceChange_DoesNotChangeOrderAlreadyCreated_ButAppliesToTheNextOne()
    {
        var t = await NewTeacher(monthly: 99_000);
        var before = await Checkout(t, ServicePlanCode.Monthly);
        await using (var db = fixture.Db())
        {
            var plan = await db.Set<ServicePlan>().SingleAsync(x => x.Code == ServicePlanCode.Monthly);
            plan.PriceVnd = 149_000; plan.AiCreditQuota = 30_000; await db.SaveChangesAsync();
        }
        (await Pay(t, before)).AmountVnd.Should().Be(99_000);
        (await Balance(t))!.Limit.Should().Be(20_000, "the period keeps the quota it was sold with");

        var next = await Buy(t, ServicePlanCode.Monthly);
        next.AmountVnd.Should().Be(149_000);
        (await Periods(t)).Last().AiCreditLimit.Should().Be(30_000);
    }

    [PostgresFact]
    public async Task PlanTakenOffSale_StopsNewOrders_ButPaidPeriodKeepsWorking()
    {
        var t = await NewTeacher();
        await Buy(t, ServicePlanCode.Monthly);
        await using (var db = fixture.Db())
        {
            var plan = await db.Set<ServicePlan>().SingleAsync(x => x.Code == ServicePlanCode.Monthly);
            plan.IsAvailable = false; await db.SaveChangesAsync();
        }
        await ((Func<Task>)(() => Checkout(t, ServicePlanCode.Monthly))).Should().ThrowAsync<BadRequestException>();
        (await TryAi(t)).Should().BeNull();
    }

    [PostgresFact]
    public async Task AdminCannotOpenAPlanForSaleAtPriceZero()
    {
        var validator = new UpdateServicePlanValidator();
        validator.Validate(new UpdateServicePlanInput(ServicePlanCode.Monthly, 0, true)).IsValid.Should().BeFalse();
        validator.Validate(new UpdateServicePlanInput(ServicePlanCode.CreditPack, 0, true)).IsValid.Should().BeFalse();
        validator.Validate(new UpdateServicePlanInput(ServicePlanCode.CreditPack, 49_000, true, 5_000)).IsValid.Should().BeTrue();
        validator.Validate(new UpdateServicePlanInput(ServicePlanCode.Free, 1, false)).IsValid.Should().BeFalse();
    }
}
