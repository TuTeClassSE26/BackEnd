using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Models.Payments;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Subscriptions;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Application.Services.Subscriptions.Validators;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Subscriptions;

public sealed class CreditPackTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 8, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IServicePlanRepository> _plans = new();
    private readonly Mock<ISubscriptionOrderRepository> _orders = new();
    private readonly Mock<ITeacherSubscriptionRepository> _subscriptions = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IDateTime> _clock = new();
    private readonly Mock<IPaymentGateway> _gateway = new();
    private readonly Guid _teacherId = Guid.NewGuid();

    public CreditPackTests()
    {
        _clock.SetupGet(c => c.UtcNow).Returns(Now);
        _gateway.SetupGet(g => g.IsEnabled).Returns(true);
        _uow.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Mock.Of<IApplicationTransaction>());

        var userId = Guid.NewGuid();
        _currentUser.SetupGet(c => c.IsAuthenticated).Returns(true);
        _currentUser.SetupGet(c => c.UserId).Returns(userId);
        _users.Setup(r => r.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Role = new Role { RoleName = RoleNames.Teacher },
                TeacherProfile = new TeacherProfile { TeacherId = _teacherId, UserId = userId },
            });
    }

    private SubscriptionPaymentService CreateSut() => new(
        _plans.Object, _orders.Object, _subscriptions.Object, _users.Object, _currentUser.Object,
        _uow.Object, _clock.Object, _gateway.Object, new CreateSubscriptionOrderValidator(),
        NullLogger<SubscriptionPaymentService>.Instance);

    private static ServicePlan Pack(bool available = true) => new()
    {
        Code = ServicePlanCode.CreditPack, Name = "Điểm AI mua thêm", PriceVnd = 50_000, DurationMonths = 0,
        AllowsAi = false, IsAvailable = available, AiCreditQuota = 5_000,
    };

    private static TeacherSubscription RunningPeriod(Guid teacherId, int limit = 20_000) => new()
    {
        TeacherId = teacherId, PlanCode = ServicePlanCode.Monthly, AllowsAi = true,
        StartsAt = Now.AddDays(-5), EndsAt = Now.AddDays(25), AiCreditLimit = limit,
    };

    [Fact]
    public async Task Create_PackWithoutRunningPlan_IsRejectedBeforeAnyOrderExists()
    {
        _plans.Setup(r => r.GetAsync(ServicePlanCode.CreditPack, It.IsAny<CancellationToken>())).ReturnsAsync(Pack());
        _subscriptions.Setup(r => r.GetActiveAiPeriodsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TeacherSubscription>());

        var act = () => CreateSut().CreateAsync(new CreateSubscriptionOrderInput(ServicePlanCode.CreditPack, Guid.NewGuid()), CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).Which.Message.Should().Contain("gói Tháng hoặc Năm");
        _orders.Verify(r => r.Add(It.IsAny<SubscriptionOrder>()), Times.Never);
    }

    [Fact]
    public async Task Create_PackNotOnSale_IsRejected()
    {
        _plans.Setup(r => r.GetAsync(ServicePlanCode.CreditPack, It.IsAny<CancellationToken>())).ReturnsAsync(Pack(available: false));

        var act = () => CreateSut().CreateAsync(new CreateSubscriptionOrderInput(ServicePlanCode.CreditPack, Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    private SubscriptionOrder PaidPackOrder(out PaymentLinkResult link)
    {
        var order = new SubscriptionOrder
        {
            TeacherId = _teacherId, PlanCode = ServicePlanCode.CreditPack, AmountVnd = 50_000, DurationMonths = 0,
            AiCredits = 5_000, OrderCode = 123, Status = SubscriptionOrderStatus.Pending, ExpiresAt = Now.AddMinutes(10),
            PaymentLinkId = "link-1",
        };
        link = new PaymentLinkResult(123, "link-1", "PAID", 50_000, 50_000, "https://pay", new[]
        {
            new GatewayTransaction("ref-1", 50_000, "VND", Now.AddMinutes(-1)),
        });
        _orders.Setup(r => r.FindByCodeAsync(123, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        _orders.Setup(r => r.GetAsync(order.SubscriptionOrderId, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        _gateway.Setup(g => g.VerifyWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VerifiedPaymentWebhook(123, "link-1", true));
        _gateway.Setup(g => g.GetAsync(123, It.IsAny<CancellationToken>())).ReturnsAsync(link);
        return order;
    }

    [Fact]
    public async Task PaidPack_AddsItsCreditsToTheRunningPeriod_AndCreatesNoNewPeriod()
    {
        var order = PaidPackOrder(out _);
        var running = RunningPeriod(_teacherId);
        _subscriptions.Setup(r => r.GetActiveAiPeriodForUpdateAsync(_teacherId, Now, It.IsAny<CancellationToken>())).ReturnsAsync(running);

        await CreateSut().HandleWebhookAsync("{}", CancellationToken.None);

        order.Status.Should().Be(SubscriptionOrderStatus.Paid);
        running.AiCreditLimit.Should().Be(25_000);
        _subscriptions.Verify(r => r.Add(It.IsAny<TeacherSubscription>()), Times.Never);
    }

    [Fact]
    public async Task PaidPack_WhenThePlanEndedMeanwhile_GoesToReviewInsteadOfLosingTheMoney()
    {
        var order = PaidPackOrder(out _);
        _subscriptions.Setup(r => r.GetActiveAiPeriodForUpdateAsync(_teacherId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherSubscription?)null);

        await CreateSut().HandleWebhookAsync("{}", CancellationToken.None);

        order.Status.Should().Be(SubscriptionOrderStatus.NeedsReview);
        order.ReviewReason.Should().Be("NO_ACTIVE_PLAN");
        _subscriptions.Verify(r => r.Add(It.IsAny<TeacherSubscription>()), Times.Never);
    }
}
