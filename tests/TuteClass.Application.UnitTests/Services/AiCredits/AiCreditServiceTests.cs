using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Domain.Entities.Ai;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace TuteClass.Application.UnitTests.Services.AiCredits;

public sealed class AiCreditServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 15, 8, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IAiCreditRepository> _repository = new();
    private readonly Mock<ITeacherSubscriptionRepository> _subscriptions = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Mock<IDateTime> _clock = new();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly List<AiCreditReservation> _reservations = [];
    private readonly List<AIRequest> _logs = [];
    private readonly TeacherSubscription _period;

    public AiCreditServiceTests()
    {
        _clock.SetupGet(c => c.UtcNow).Returns(() => Now);
        _currentUser.SetupGet(c => c.UserId).Returns(_userId);
        _unitOfWork
            .Setup(u => u.ExecuteInLockingTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task>, CancellationToken>((op, ct) => op(ct));

        _period = new TeacherSubscription
        {
            TeacherId = _teacherId,
            PlanCode = ServicePlanCode.Monthly,
            AllowsAi = true,
            StartsAt = Now.AddDays(-5),
            EndsAt = Now.AddDays(25),
            AiCreditLimit = 1000,
        };
        _repository.Setup(r => r.GetActivePeriodAsync(_teacherId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _period);
        _repository.Setup(r => r.GetPeriodAsync(_period.TeacherSubscriptionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _period);
        _repository.Setup(r => r.AddReservation(It.IsAny<AiCreditReservation>()))
            .Callback<AiCreditReservation>(_reservations.Add);
        _repository.Setup(r => r.AddUsageLog(It.IsAny<AIRequest>())).Callback<AIRequest>(_logs.Add);
        _repository.Setup(r => r.GetReservationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _reservations.SingleOrDefault(x => x.ReservationId == id));
        _repository.Setup(r => r.FindReservationKeyAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _reservations.SingleOrDefault(x => x.ReservationId == id) is { } r
                ? (r.ReservationId, r.TeacherId)
                : null);
        _repository.Setup(r => r.FindReservationKeyByReferenceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _reservations.SingleOrDefault(x => x.ReferenceId == id) is { } r
                ? (r.ReservationId, r.TeacherId)
                : null);
    }

    private static AiCreditOptions DefaultOptions() => new()
    {
        UsdPerCredit = 0.0001m,
        UnpricedTokensPerCredit = 100,
        Estimates = new() { ["Test"] = new AiCreditEstimate(100, 10) },
    };

    private AiCreditService CreateSut(AiCreditOptions? options = null) => new(
        _repository.Object,
        _subscriptions.Object,
        _unitOfWork.Object,
        _currentUser.Object,
        _clock.Object,
        MsOptions.Create(options ?? DefaultOptions()),
        NullLogger<AiCreditService>.Instance);

    private static AiUsage Usage(decimal costUsd, int input = 1000, int output = 500) => new(input, output, 0, costUsd, 0);

    // ---- estimates and conversion ----

    [Fact]
    public void Estimate_UsesBasePlusPerUnit_AndDefaultsForUnknownFeatures()
    {
        var options = DefaultOptions();

        options.Estimate("Test", 5).Should().Be(150);
        options.Estimate(AiFeatures.ExamImport, 0).Should().Be(AiFeatures.Defaults[AiFeatures.ExamImport].Base);
        options.Estimate("Unknown", 3).Should().Be(500);
    }

    [Fact]
    public void ToCredits_RoundsCostUpAndBillsUnpricedTokensByCount()
    {
        var options = DefaultOptions();

        options.ToCredits(Usage(0.00123m)).Should().Be(13);
        options.ToCredits(new AiUsage(250, 50, 0, 0m, 300)).Should().Be(3);
        options.ToCredits(AiUsage.None).Should().Be(0);
        options.ToCredits(new AiUsage(5, 0, 0, 0.000001m, 0)).Should().Be(1);
    }

    // ---- reserve ----

    [Fact]
    public async Task Reserve_HoldsEstimateUnderTeacherLock()
    {
        var id = await CreateSut().ReserveAsync(_teacherId, "Test", 5, referenceId: null, CancellationToken.None);

        _period.AiCreditsReserved.Should().Be(150);
        _period.AiCreditsAvailable.Should().Be(850);
        var reservation = _reservations.Single();
        reservation.ReservationId.Should().Be(id);
        reservation.Status.Should().Be(AiCreditReservationStatus.Reserved);
        reservation.RequestedByUserId.Should().Be(_userId);
        reservation.ExpiresAt.Should().Be(Now.AddMinutes(15));
        _subscriptions.Verify(s => s.LockTeacherAsync(_teacherId, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reserve_ForJob_UsesJobTtlAndReference()
    {
        var outboxId = Guid.NewGuid();

        await CreateSut().ReserveAsync(_teacherId, "Test", 0, outboxId, CancellationToken.None);

        _reservations.Single().ReferenceId.Should().Be(outboxId);
        _reservations.Single().ExpiresAt.Should().Be(Now.AddMinutes(180));
    }

    [Fact]
    public async Task Reserve_SecondFeatureWhileFirstStillRuns_IsRefusedWhenHoldsExhaustBalance()
    {
        _period.AiCreditLimit = 250;
        var sut = CreateSut();
        await sut.ReserveAsync(_teacherId, "Test", 10, null, CancellationToken.None); // holds 200

        var act = () => sut.ReserveAsync(_teacherId, "Test", 10, null, CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be(AiCreditService.InsufficientCode);
        _period.AiCreditsReserved.Should().Be(200);
        _reservations.Should().HaveCount(1);
    }

    [Fact]
    public async Task Reserve_WithoutActiveAiPeriod_ThrowsForbidden()
    {
        _repository.Setup(r => r.GetActivePeriodAsync(_teacherId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherSubscription?)null);

        var act = () => CreateSut().ReserveAsync(_teacherId, "Test", 0, null, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Reserve_AllowOverdraft_HoldsPastBalance()
    {
        _period.AiCreditsUsed = 1000;

        await CreateSut().ReserveAsync(_teacherId, "Test", 0, Guid.NewGuid(), allowOverdraft: true, CancellationToken.None);

        _period.AiCreditsReserved.Should().Be(100);
    }

    // ---- pre-check (incidental work charged afterwards, e.g. OCR) ----

    [Fact]
    public async Task EnsureAvailable_EnoughCredits_PassesWithoutHoldingAnything()
    {
        await CreateSut().EnsureAvailableAsync(_teacherId, 1000, CancellationToken.None);

        _period.AiCreditsReserved.Should().Be(0);
        _reservations.Should().BeEmpty();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EnsureAvailable_NotEnoughCredits_ThrowsInsufficient()
    {
        _period.AiCreditsUsed = 900;

        var act = () => CreateSut().EnsureAvailableAsync(_teacherId, 150, CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).Which.Code.Should().Be(AiCreditService.InsufficientCode);
    }

    [Fact]
    public async Task EnsureAvailable_CreditsHeldByRunningWork_CountAgainstTheBalance()
    {
        _period.AiCreditsReserved = 950;

        var act = () => CreateSut().EnsureAvailableAsync(_teacherId, 100, CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task EnsureAvailable_WithoutActiveAiPeriod_ThrowsForbidden()
    {
        _repository.Setup(r => r.GetActivePeriodAsync(_teacherId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherSubscription?)null);

        var act = () => CreateSut().EnsureAvailableAsync(_teacherId, 1, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    // ---- settle / release ----

    [Fact]
    public async Task Settle_ChargesRealUsage_RemovesHold_AndLogsRequest()
    {
        var sut = CreateSut();
        var id = await sut.ReserveAsync(_teacherId, "Test", 0, null, CancellationToken.None);

        await sut.SettleAsync(id, Usage(0.0042m), usageReported: true, CancellationToken.None);

        _period.AiCreditsReserved.Should().Be(0);
        _period.AiCreditsUsed.Should().Be(42);
        var reservation = _reservations.Single();
        reservation.Status.Should().Be(AiCreditReservationStatus.Settled);
        reservation.ChargedCredits.Should().Be(42);
        reservation.InputTokens.Should().Be(1000);
        _logs.Single().FeatureType.Should().Be("Test");
        _logs.Single().TokenUsed.Should().Be(1500);
        _logs.Single().UserId.Should().Be(_userId);
    }

    [Fact]
    public async Task Settle_SmallOverrunPastEstimate_IsChargedInFull()
    {
        _period.AiCreditLimit = 100;
        var sut = CreateSut();
        var id = await sut.ReserveAsync(_teacherId, "Test", 0, null, CancellationToken.None);

        await sut.SettleAsync(id, Usage(0.0130m), usageReported: true, CancellationToken.None);

        _period.AiCreditsUsed.Should().Be(130);
        _period.AiCreditsAvailable.Should().Be(0);
    }

    [Fact]
    public async Task Settle_Twice_ChargesOnce()
    {
        var sut = CreateSut();
        var id = await sut.ReserveAsync(_teacherId, "Test", 0, null, CancellationToken.None);

        await sut.SettleAsync(id, Usage(0.001m), true, CancellationToken.None);
        await sut.SettleAsync(id, Usage(0.001m), true, CancellationToken.None);

        _period.AiCreditsUsed.Should().Be(10);
        _logs.Should().HaveCount(1);
    }

    [Fact]
    public async Task Release_WithoutUsage_ReturnsHoldWithoutCharge()
    {
        var sut = CreateSut();
        var id = await sut.ReserveAsync(_teacherId, "Test", 0, null, CancellationToken.None);

        await sut.ReleaseAsync(id, AiUsage.None, CancellationToken.None);

        _period.AiCreditsReserved.Should().Be(0);
        _period.AiCreditsUsed.Should().Be(0);
        _reservations.Single().Status.Should().Be(AiCreditReservationStatus.Released);
        _logs.Should().BeEmpty();
    }

    [Fact]
    public async Task Release_AfterPartialUsage_StillChargesConsumedTokens()
    {
        var sut = CreateSut();
        var id = await sut.ReserveAsync(_teacherId, "Test", 0, null, CancellationToken.None);

        await sut.ReleaseAsync(id, Usage(0.0005m), CancellationToken.None);

        _period.AiCreditsUsed.Should().Be(5);
        _reservations.Single().Status.Should().Be(AiCreditReservationStatus.Settled);
    }

    // ---- queued jobs ----

    [Fact]
    public async Task CompleteJob_SucceededWithoutUsageHeaders_ChargesEstimate()
    {
        var sut = CreateSut();
        var outboxId = Guid.NewGuid();
        await sut.ReserveAsync(_teacherId, "Test", 2, outboxId, CancellationToken.None);

        await sut.CompleteJobAsync(outboxId, usage: null, succeeded: true, CancellationToken.None);

        _period.AiCreditsUsed.Should().Be(120);
        _period.AiCreditsReserved.Should().Be(0);
    }

    [Fact]
    public async Task CompleteJob_FailedWithUsage_ChargesUsage()
    {
        var sut = CreateSut();
        var outboxId = Guid.NewGuid();
        await sut.ReserveAsync(_teacherId, "Test", 0, outboxId, CancellationToken.None);

        await sut.CompleteJobAsync(outboxId, Usage(0.002m), succeeded: false, CancellationToken.None);

        _period.AiCreditsUsed.Should().Be(20);
    }

    [Fact]
    public async Task CompleteJob_UnknownReference_IsIgnored()
    {
        await CreateSut().CompleteJobAsync(Guid.NewGuid(), Usage(0.01m), true, CancellationToken.None);

        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExpiredHold_ReturnsCredits_AndLateResultIsStillCharged()
    {
        var sut = CreateSut();
        var outboxId = Guid.NewGuid();
        var id = await sut.ReserveAsync(_teacherId, "Test", 0, outboxId, CancellationToken.None);
        _reservations.Single().ExpiresAt = Now.AddMinutes(-1);
        _repository.Setup(r => r.ListExpiredReservationIdsAsync(Now, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([id]);

        var expired = await sut.ExpireStaleAsync(CancellationToken.None);
        await sut.CompleteJobAsync(outboxId, Usage(0.003m), true, CancellationToken.None);

        expired.Should().Be(1);
        _period.AiCreditsReserved.Should().Be(0);
        _period.AiCreditsUsed.Should().Be(30);
        _reservations.Single().Status.Should().Be(AiCreditReservationStatus.Settled);
    }

    // ---- direct calls ----

    [Fact]
    public async Task Run_ChargesUsageCapturedDuringTheCall()
    {
        var result = await CreateSut().RunAsync(_teacherId, "Test", 0, _ =>
        {
            AiUsageScope.Record(Usage(0.0025m));
            return Task.FromResult("done");
        }, CancellationToken.None);

        result.Should().Be("done");
        _period.AiCreditsUsed.Should().Be(25);
        _period.AiCreditsReserved.Should().Be(0);
    }

    [Fact]
    public async Task Run_WhenNoAiCallHappened_ChargesNothing()
    {
        await CreateSut().RunAsync(_teacherId, "Test", 0, _ => Task.FromResult(1), CancellationToken.None);

        _period.AiCreditsUsed.Should().Be(0);
        _period.AiCreditsReserved.Should().Be(0);
    }

    [Fact]
    public async Task Run_WhenCallFails_ReturnsHoldAndRethrows()
    {
        var act = () => CreateSut().RunAsync<int>(_teacherId, "Test", 0,
            _ => throw new TimeoutException("AI down"), CancellationToken.None);

        await act.Should().ThrowAsync<TimeoutException>();
        _period.AiCreditsReserved.Should().Be(0);
        _reservations.Single().Status.Should().Be(AiCreditReservationStatus.Released);
    }

    [Fact]
    public async Task Run_Nested_ReservesOnceAndChargesAllUsageToOuterCall()
    {
        var sut = CreateSut();

        await sut.RunAsync(_teacherId, "Test", 0, async ct =>
        {
            AiUsageScope.Record(Usage(0.001m));
            await sut.RunAsync(_teacherId, "Test", 0, _ =>
            {
                AiUsageScope.Record(Usage(0.002m));
                return Task.FromResult(0);
            }, ct);
            return 0;
        }, CancellationToken.None);

        _reservations.Should().HaveCount(1);
        _period.AiCreditsUsed.Should().Be(30);
    }

    [Fact]
    public async Task ChargeUsage_AddsUsageWithoutHold()
    {
        await CreateSut().ChargeUsageAsync(_teacherId, AiFeatures.EssayOcr, Usage(0.0009m), CancellationToken.None);

        _period.AiCreditsUsed.Should().Be(9);
        _logs.Single().FeatureType.Should().Be(AiFeatures.EssayOcr);
    }

    // ---- admin ----

    [Fact]
    public async Task SetLimitForUser_ChangesActivePeriodLimit()
    {
        _period.AiCreditsUsed = 300;
        _repository.Setup(r => r.GetTeacherIdByUserIdAsync(_userId, It.IsAny<CancellationToken>())).ReturnsAsync(_teacherId);

        var balance = await CreateSut().SetLimitForUserAsync(_userId, 5000, CancellationToken.None);

        _period.AiCreditLimit.Should().Be(5000);
        balance.Available.Should().Be(4700);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100_000_001)]
    public async Task SetLimitForUser_OutOfRange_ThrowsBadRequest(int limit)
    {
        var act = () => CreateSut().SetLimitForUserAsync(_userId, limit, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task SetLimitForUser_NotATeacher_ThrowsBadRequest()
    {
        var act = () => CreateSut().SetLimitForUserAsync(Guid.NewGuid(), 10, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>();
    }
}
