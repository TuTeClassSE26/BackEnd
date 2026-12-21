using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Admin;
using TuteClass.Application.Services.Admin.Models;
using TuteClass.Application.Services.Auth;
using TuteClass.Application.Services.Auth.Models;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Admin;

public sealed class AdminServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 14, 8, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IClassRepository> _classes = new();
    private readonly Mock<INotificationOutboxWriter> _outbox = new();
    private readonly Mock<ISubjectRepository> _subjects = new();
    private readonly Mock<ISubscriptionOrderRepository> _orders = new();
    private readonly Mock<ITeacherSubscriptionRepository> _teacherSubscriptions = new();
    private readonly Mock<IAiRequestRepository> _aiRequests = new();
    private readonly Mock<IAuthService> _auth = new();
    private readonly Mock<IPasswordHasher> _passwordHasher = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Mock<IDateTime> _clock = new();
    private readonly Mock<IUserAccessCache> _accessCache = new();
    private readonly Mock<INotificationRealtimePublisher> _realtime = new();
    private readonly Guid _adminId = Guid.NewGuid();

    public AdminServiceTests()
    {
        _clock.SetupGet(c => c.UtcNow).Returns(Now);
        _currentUser.SetupGet(c => c.UserId).Returns(_adminId);
        _unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IApplicationTransaction>());
        _users.Setup(r => r.GetActiveRefreshTokensAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RefreshToken>());
        _teacherSubscriptions.Setup(r => r.GetActiveAiPeriodsAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TeacherSubscription>());
    }

    private AdminService CreateSut() => new(
        _users.Object,
        _classes.Object,
        _subjects.Object,
        _orders.Object,
        _teacherSubscriptions.Object,
        _aiRequests.Object,
        _passwordHasher.Object,
        _unitOfWork.Object,
        _currentUser.Object,
        _clock.Object,
        Microsoft.Extensions.Options.Options.Create(new TuteClass.Application.Services.AiCredits.AiCreditOptions { UsdToVndRate = 25_000m }),
        _auth.Object,
        _accessCache.Object,
        _realtime.Object,
        _outbox.Object);

    [Fact]
    public async Task GetOverview_BuildsRevenueAndCumulativeGrowthFromRealData()
    {
        _users.Setup(r => r.GetUserStatsAsync(It.IsAny<CancellationToken>())).ReturnsAsync((10, 4, 5, 9));
        _users.Setup(r => r.GetRegistrationsSinceAsync(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<(string, DateTime)>
            {
                (RoleNames.Teacher, new DateTime(2026, 10, 5, 0, 0, 0, DateTimeKind.Utc)),
                (RoleNames.Student, new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc)),
                (RoleNames.Student, new DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc))
            });
        _classes.Setup(r => r.GetClassStatsAsync(It.IsAny<CancellationToken>())).ReturnsAsync((7, 3));
        _orders.Setup(r => r.GetRevenueStatsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((500_000L, new List<SubscriptionOrder>
            {
                new() { AmountVnd = 100_000, PaidAt = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc) },
                new() { AmountVnd = 200_000, PaidAt = new DateTime(2026, 9, 15, 0, 0, 0, DateTimeKind.Utc) }
            }));
        _subjects.Setup(r => r.CountSubjectRequestsAsync(nameof(SubjectRequestStatus.Pending), It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);
        _teacherSubscriptions.Setup(r => r.GetActivePlanStatsAsync(It.IsAny<DateTime>(), 7, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActivePlanStats(1, 1, 1, 0, 20_000, 5_000, 240_000, 30_000));
        _aiRequests.Setup(r => r.GetTotalCostAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(2m);

        var result = await CreateSut().GetOverviewAsync();

        result.Plans.Should().Be(new AdminPlanSummary(Free: 2, Monthly: 1, Yearly: 1, ExpiringSoon: 1, LowCredits: 0, MonthlyCreditsGranted: 20_000, MonthlyCreditsUsed: 5_000, YearlyCreditsGranted: 240_000, YearlyCreditsUsed: 30_000));
        result.MonthAiCostUsd.Should().Be(2m);
        result.MonthAiCostVnd.Should().Be(50_000);
        result.TotalAiCostVnd.Should().Be(50_000);
        result.RevenueChart.Select(p => p.AiCostVnd).Should().OnlyContain(c => c == 50_000);

        result.TotalClasses.Should().Be(7);
        result.ActiveClasses.Should().Be(3);
        result.TotalRevenueVnd.Should().Be(500_000);
        result.MonthRevenueVnd.Should().Be(100_000);
        result.PendingSubjectRequests.Should().Be(2);

        result.RevenueChart.Select(p => p.Month).Should().Equal(
            "06/2026", "07/2026", "08/2026", "09/2026", "10/2026", "11/2026");
        result.RevenueChart.Select(p => p.RevenueVnd).Should().Equal(0, 0, 0, 200_000, 0, 100_000);

        result.UserGrowthChart.Select(p => p.Teachers).Should().Equal(3, 3, 3, 3, 4, 4);
        result.UserGrowthChart.Select(p => p.Students).Should().Equal(3, 3, 3, 3, 3, 5);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("")]
    [InlineData("2")]
    public async Task UpdateUserStatus_InvalidStatus_ThrowsBadRequest(string status)
    {
        var act = () => CreateSut().UpdateUserStatusAsync(Guid.NewGuid(), status);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task UpdateUserStatus_Self_ThrowsBadRequest()
    {
        var act = () => CreateSut().UpdateUserStatusAsync(_adminId, nameof(UserStatus.Banned));

        await act.Should().ThrowAsync<BadRequestException>();
        _users.Verify(r => r.UpdateUserStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateUserStatus_StoresCanonicalEnumName()
    {
        var userId = Guid.NewGuid();
        _users.Setup(r => r.UpdateUserStatusAsync(userId, "Banned", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await CreateSut().UpdateUserStatusAsync(userId, "banned");

        result.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateClassStatus_InvalidStatus_ThrowsBadRequest()
    {
        var act = () => CreateSut().UpdateClassStatusAsync(Guid.NewGuid(), "Closed");

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("quá ngắn")]
    public async Task UpdateClassStatus_CancelWithoutValidReason_ThrowsBadRequest(string? reason)
    {
        var act = () => CreateSut().UpdateClassStatusAsync(Guid.NewGuid(), "Cancelled", reason);

        await act.Should().ThrowAsync<BadRequestException>().Where(e => e.Code == "Class.CancelReasonRequired");
        _classes.Verify(r => r.UpdateClassStatusAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateClassStatus_CancelWithReason_StoresTrimmedReasonAndNotifiesTeacherAndStudents()
    {
        var classId = Guid.NewGuid();
        var teacherUserId = Guid.NewGuid();
        var studentIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        _classes.Setup(r => r.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TuteClass.Domain.Entities.Classes.ClassEntity { ClassId = classId, ClassName = "Toán 9A", Status = "Active" });
        _classes.Setup(r => r.GetActiveStudentUserIdsForClassAsync(classId, It.IsAny<CancellationToken>())).ReturnsAsync(studentIds);
        _classes.Setup(r => r.GetTeacherUserIdForClassAsync(classId, It.IsAny<CancellationToken>())).ReturnsAsync(teacherUserId);
        _classes.Setup(r => r.UpdateClassStatusAsync(classId, "Cancelled", "Vi phạm nội dung", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await CreateSut().UpdateClassStatusAsync(classId, "Cancelled", "  Vi phạm nội dung  ");

        result.Should().BeTrue();
        _outbox.Verify(o => o.EnqueueAsync(
            It.Is<NotificationOutboxEnqueueCommand>(c =>
                c.EventType == NotificationEventTypes.ClassCancelled
                && c.ClassId == classId
                && c.Content.Contains("Vi phạm nội dung")
                && c.RecipientUserIds.Count == 3
                && c.RecipientUserIds.Contains(teacherUserId)
                && studentIds.All(id => c.RecipientUserIds.Contains(id))),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateClassStatus_AlreadyCancelled_UpdatesReasonWithoutNotifyingAgain()
    {
        var classId = Guid.NewGuid();
        _classes.Setup(r => r.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TuteClass.Domain.Entities.Classes.ClassEntity { ClassId = classId, ClassName = "Toán 9A", Status = "Cancelled" });
        _classes.Setup(r => r.UpdateClassStatusAsync(classId, "Cancelled", "Lý do được sửa lại", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        (await CreateSut().UpdateClassStatusAsync(classId, "Cancelled", "Lý do được sửa lại")).Should().BeTrue();

        _outbox.Verify(o => o.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateClassStatus_CancelUnknownClass_ReturnsFalseWithoutNotifying()
    {
        _classes.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TuteClass.Domain.Entities.Classes.ClassEntity?)null);

        (await CreateSut().UpdateClassStatusAsync(Guid.NewGuid(), "Cancelled", "Lớp không còn tồn tại")).Should().BeFalse();

        _outbox.Verify(o => o.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateClassStatus_Reopen_ClearsReasonAndNotifiesTeacherAndStudents()
    {
        var classId = Guid.NewGuid();
        var teacherUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        _classes.Setup(r => r.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TuteClass.Domain.Entities.Classes.ClassEntity { ClassId = classId, ClassName = "Toán 9A", Status = "Cancelled" });
        _classes.Setup(r => r.GetActiveStudentUserIdsForClassAsync(classId, It.IsAny<CancellationToken>())).ReturnsAsync(new List<Guid> { studentId });
        _classes.Setup(r => r.GetTeacherUserIdForClassAsync(classId, It.IsAny<CancellationToken>())).ReturnsAsync(teacherUserId);
        _classes.Setup(r => r.UpdateClassStatusAsync(classId, "Active", null, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        (await CreateSut().UpdateClassStatusAsync(classId, "Active", "bị bỏ qua")).Should().BeTrue();

        _outbox.Verify(o => o.EnqueueAsync(
            It.Is<NotificationOutboxEnqueueCommand>(c =>
                c.EventType == NotificationEventTypes.ClassReopened
                && c.ClassId == classId
                && c.RecipientUserIds.Count == 2
                && c.RecipientUserIds.Contains(teacherUserId)
                && c.RecipientUserIds.Contains(studentId)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateClassStatus_ActiveOnAlreadyActiveClass_DoesNotNotify()
    {
        var classId = Guid.NewGuid();
        _classes.Setup(r => r.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TuteClass.Domain.Entities.Classes.ClassEntity { ClassId = classId, ClassName = "Toán 9A", Status = "Active" });
        _classes.Setup(r => r.UpdateClassStatusAsync(classId, "Active", null, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        (await CreateSut().UpdateClassStatusAsync(classId, "Active")).Should().BeTrue();

        _outbox.Verify(o => o.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateClassStatus_AdminCannotComplete_ThrowsBadRequest()
    {
        var act = () => CreateSut().UpdateClassStatusAsync(Guid.NewGuid(), "Completed");

        await act.Should().ThrowAsync<BadRequestException>().Where(e => e.Code == "Class.AdminStatusNotAllowed");
    }

    [Fact]
    public async Task SendPasswordReset_UnknownUser_ReturnsNull()
    {
        _users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        (await CreateSut().SendPasswordResetAsync(Guid.NewGuid())).Should().BeNull();
        _auth.Verify(a => a.ForgotPasswordAsync(It.IsAny<ForgotPasswordInput>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendPasswordReset_GoogleOnlyAccount_ThrowsBadRequest()
    {
        var user = new User { UserId = Guid.NewGuid(), Email = "g@x.vn", Provider = "Google", PasswordHash = null! };
        _users.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var act = () => CreateSut().SendPasswordResetAsync(user.UserId);

        await act.Should().ThrowAsync<BadRequestException>();
        _auth.Verify(a => a.ForgotPasswordAsync(It.IsAny<ForgotPasswordInput>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendPasswordReset_EmailsTheUserNotTheAdmin_AndNeverTouchesThePassword()
    {
        var user = new User { UserId = Guid.NewGuid(), Email = "u@x.vn", Provider = "Local", PasswordHash = "old" };
        _users.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var response = new ForgotPasswordResponseDto(5, Now.AddMinutes(5), Now.AddSeconds(60));
        _auth.Setup(a => a.ForgotPasswordAsync(It.Is<ForgotPasswordInput>(i => i.Email == "u@x.vn"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        var result = await CreateSut().SendPasswordResetAsync(user.UserId);

        result.Should().Be(response);
        user.PasswordHash.Should().Be("old");
        _passwordHasher.Verify(h => h.Hash(It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("Banned")]
    [InlineData("Inactive")]
    public async Task UpdateUserStatus_Locked_InvalidatesCacheAndNotifiesUser(string status)
    {
        var userId = Guid.NewGuid();
        _users.Setup(r => r.UpdateUserStatusAsync(userId, status, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await CreateSut().UpdateUserStatusAsync(userId, status);

        _accessCache.Verify(c => c.Invalidate(userId), Times.Once);
        _realtime.Verify(r => r.PublishAccountLockedAsync(
            userId,
            It.Is<string>(m => m.Contains("quản trị viên") && m.Contains("liên hệ")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateUserStatus_Inactive_RevokesActiveSessions()
    {
        var userId = Guid.NewGuid();
        var token = new RefreshToken { UserId = userId };
        _users.Setup(r => r.UpdateUserStatusAsync(userId, "Inactive", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _users.Setup(r => r.GetActiveRefreshTokensAsync(userId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RefreshToken> { token });

        await CreateSut().UpdateUserStatusAsync(userId, nameof(UserStatus.Inactive));

        token.RevokedAt.Should().Be(Now);
    }

    [Fact]
    public async Task UpdateUserStatus_Reactivated_InvalidatesCacheWithoutLockNotice()
    {
        var userId = Guid.NewGuid();
        _users.Setup(r => r.UpdateUserStatusAsync(userId, "Active", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await CreateSut().UpdateUserStatusAsync(userId, nameof(UserStatus.Active));

        _accessCache.Verify(c => c.Invalidate(userId), Times.Once);
        _realtime.Verify(r => r.PublishAccountLockedAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateUserStatus_UnknownUser_DoesNotTouchCacheOrSessions()
    {
        var userId = Guid.NewGuid();
        _users.Setup(r => r.UpdateUserStatusAsync(userId, "Banned", It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await CreateSut().UpdateUserStatusAsync(userId, nameof(UserStatus.Banned));

        result.Should().BeFalse();
        _accessCache.Verify(c => c.Invalidate(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task UpdateUserStatus_Banned_RevokesActiveSessions()
    {
        var userId = Guid.NewGuid();
        var token = new RefreshToken { UserId = userId };
        _users.Setup(r => r.UpdateUserStatusAsync(userId, "Banned", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _users.Setup(r => r.GetActiveRefreshTokensAsync(userId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RefreshToken> { token });

        await CreateSut().UpdateUserStatusAsync(userId, nameof(UserStatus.Banned));

        token.RevokedAt.Should().Be(Now);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetUsers_InvalidPaging_ThrowsBadRequest()
    {
        var act = () => CreateSut().GetUsersAsync(0, 10, null, null, null);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    // ---- User list with plan columns ----

    private static User TeacherUser(Guid teacherId) => new()
    {
        UserId = Guid.NewGuid(), FullName = "T", Email = "t@x.vn", Role = new Role { RoleName = RoleNames.Teacher },
        Status = "Active", TeacherProfile = new TeacherProfile { TeacherId = teacherId },
    };

    [Fact]
    public async Task GetUsers_ShowsPlanEndAndCredits_ForTeachers_AndNothingForStudents()
    {
        var paid = TeacherUser(Guid.NewGuid());
        var free = TeacherUser(Guid.NewGuid());
        var student = new User
        {
            UserId = Guid.NewGuid(), FullName = "S", Email = "s@x.vn", Role = new Role { RoleName = RoleNames.Student },
            Status = "Active", StudentProfile = new StudentProfile(),
        };
        _users.Setup(r => r.GetPagedUsersAsync(1, 10, null, null, null, null, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<User> { paid, free, student }, 3));
        var period = new TeacherSubscription
        {
            TeacherId = paid.TeacherProfile!.TeacherId, PlanCode = ServicePlanCode.Monthly, AllowsAi = true,
            EndsAt = Now.AddDays(3), AiCreditLimit = 20_000, AiCreditsUsed = 15_000, AiCreditsReserved = 500,
        };
        _teacherSubscriptions.Setup(r => r.GetActiveAiPeriodsAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2), Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TeacherSubscription> { period });

        var result = await CreateSut().GetUsersAsync(1, 10, null, null, null);

        var byId = result.Items.ToDictionary(x => x.UserId);
        byId[paid.UserId].PlanCode.Should().Be("Monthly");
        byId[paid.UserId].PlanEndsAt.Should().Be(period.EndsAt);
        byId[paid.UserId].AiCreditLimit.Should().Be(20_000);
        byId[paid.UserId].AiCreditsAvailable.Should().Be(4_500);
        byId[free.UserId].PlanCode.Should().Be("Free");
        byId[free.UserId].AiCreditsAvailable.Should().BeNull();
        byId[student.UserId].PlanCode.Should().BeNull();
    }

    [Fact]
    public async Task GetUsers_PassesPlanFilterAndClockToTheRepository()
    {
        _users.Setup(r => r.GetPagedUsersAsync(1, 10, null, null, null, "LowCredits", Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<User>(), 0));

        var result = await CreateSut().GetUsersAsync(1, 10, null, null, null, " LowCredits ");

        result.TotalCount.Should().Be(0);
        _users.Verify(r => r.GetPagedUsersAsync(1, 10, null, null, null, "LowCredits", Now, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetUsers_UnknownPlanFilter_ThrowsBadRequest()
    {
        var act = () => CreateSut().GetUsersAsync(1, 10, null, null, null, "Platinum");

        await act.Should().ThrowAsync<BadRequestException>();
    }

    // ---- Revenue vs AI cost ----

    [Fact]
    public async Task GetRevenueReport_SplitsRevenueAndAiCostByPlan_AndKeepsUnmatchedCostAsOther()
    {
        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        _orders.Setup(r => r.GetRevenueByPlanAsync(from, to, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<(ServicePlanCode, int, long)> { (ServicePlanCode.Monthly, 4, 400_000), (ServicePlanCode.Yearly, 1, 1_000_000) });
        _aiRequests.Setup(r => r.GetCostByPlanAsync(from, to, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<ServicePlanCode, decimal> { [ServicePlanCode.Monthly] = 2m, [ServicePlanCode.Yearly] = 10m });
        _aiRequests.Setup(r => r.GetTotalCostAsync(from, to, It.IsAny<CancellationToken>())).ReturnsAsync(13m);

        var report = await CreateSut().GetRevenueReportAsync("2026-11");

        report.Month.Should().Be("2026-11");
        report.UsdToVndRate.Should().Be(25_000m);
        var monthly = report.Rows.Single(x => x.PlanCode == "Monthly");
        monthly.PaidOrders.Should().Be(4);
        monthly.AiCostVnd.Should().Be(50_000);
        monthly.MarginVnd.Should().Be(350_000);
        report.Rows.Single(x => x.PlanCode == "Yearly").MarginVnd.Should().Be(750_000);
        var other = report.Rows.Single(x => x.PlanCode == "Other");
        other.AiCostUsd.Should().Be(1m);
        other.MarginVnd.Should().Be(-25_000);
        report.TotalRevenueVnd.Should().Be(1_400_000);
        report.TotalAiCostVnd.Should().Be(325_000);
        report.TotalMarginVnd.Should().Be(1_075_000);
    }

    [Fact]
    public async Task GetRevenueReport_WithoutMonth_UsesCurrentMonth_AndOmitsEmptyOtherRow()
    {
        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        _orders.Setup(r => r.GetRevenueByPlanAsync(from, from.AddMonths(1), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<(ServicePlanCode, int, long)>());
        _aiRequests.Setup(r => r.GetCostByPlanAsync(from, from.AddMonths(1), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<ServicePlanCode, decimal>());
        _aiRequests.Setup(r => r.GetTotalCostAsync(from, from.AddMonths(1), It.IsAny<CancellationToken>())).ReturnsAsync(0m);

        var report = await CreateSut().GetRevenueReportAsync(null);

        report.Month.Should().Be("2026-11");
        report.Rows.Select(x => x.PlanCode).Should().Equal("Monthly", "Yearly");
        report.TotalMarginVnd.Should().Be(0);
    }

    [Fact]
    public async Task GetRevenueReport_ListsCreditPackSalesAsRevenueWithoutAiCost()
    {
        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = from.AddMonths(1);
        _orders.Setup(r => r.GetRevenueByPlanAsync(from, to, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<(ServicePlanCode, int, long)> { (ServicePlanCode.CreditPack, 3, 150_000) });
        _aiRequests.Setup(r => r.GetCostByPlanAsync(from, to, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<ServicePlanCode, decimal>());
        _aiRequests.Setup(r => r.GetTotalCostAsync(from, to, It.IsAny<CancellationToken>())).ReturnsAsync(0m);

        var report = await CreateSut().GetRevenueReportAsync("2026-11");

        var pack = report.Rows.Single(x => x.PlanCode == "CreditPack");
        pack.PaidOrders.Should().Be(3);
        pack.AiCostVnd.Should().Be(0);
        pack.MarginVnd.Should().Be(150_000);
        report.TotalRevenueVnd.Should().Be(150_000);
    }

    [Fact]
    public async Task ApproveOrder_CreditPack_AddsCreditsToTheRunningPeriodInsteadOfQueuingAPlan()
    {
        var order = NeedsReviewOrder("NO_ACTIVE_PLAN");
        order.PlanCode = ServicePlanCode.CreditPack;
        order.DurationMonths = 0;
        order.AiCredits = 5_000;
        var running = new TeacherSubscription { TeacherId = order.TeacherId, AllowsAi = true, StartsAt = Now.AddDays(-1), EndsAt = Now.AddDays(20), AiCreditLimit = 20_000 };
        _teacherSubscriptions.Setup(r => r.GetActiveAiPeriodForUpdateAsync(order.TeacherId, Now, It.IsAny<CancellationToken>())).ReturnsAsync(running);

        var result = await CreateSut().ApproveSubscriptionOrderAsync(order.SubscriptionOrderId);

        result.Should().BeTrue();
        running.AiCreditLimit.Should().Be(25_000);
        order.Status.Should().Be(SubscriptionOrderStatus.Paid);
        _teacherSubscriptions.Verify(r => r.Add(It.IsAny<TeacherSubscription>()), Times.Never);
    }

    [Fact]
    public async Task ApproveOrder_CreditPackWithoutRunningPlan_ThrowsConflictAndStaysInReview()
    {
        var order = NeedsReviewOrder("NO_ACTIVE_PLAN");
        order.PlanCode = ServicePlanCode.CreditPack;
        order.DurationMonths = 0;
        order.AiCredits = 5_000;
        _teacherSubscriptions.Setup(r => r.GetActiveAiPeriodForUpdateAsync(order.TeacherId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TeacherSubscription?)null);

        var act = () => CreateSut().ApproveSubscriptionOrderAsync(order.SubscriptionOrderId);

        await act.Should().ThrowAsync<ConflictException>();
        order.Status.Should().Be(SubscriptionOrderStatus.NeedsReview);
    }

    [Theory]
    [InlineData("2027-01")]
    [InlineData("2026-13")]
    [InlineData("November")]
    public async Task GetRevenueReport_InvalidOrFutureMonth_ThrowsBadRequest(string month)
    {
        var act = () => CreateSut().GetRevenueReportAsync(month);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    // ---- Create user ----

    private static AdminCreateUserInput ValidInput(string role = RoleNames.Teacher) =>
        new("  Nguyễn Văn A ", " Teacher.New@Example.com ", "Password123", role, " 0901234567 ");

    [Fact]
    public async Task CreateUser_Teacher_CreatesUnverifiedAccountAndSendsVerificationEmail()
    {
        var role = new Role { RoleId = RoleNames.TeacherRoleId, RoleName = RoleNames.Teacher };
        _users.Setup(r => r.GetRoleByNameAsync(RoleNames.Teacher, It.IsAny<CancellationToken>())).ReturnsAsync(role);
        _passwordHasher.Setup(h => h.Hash("Password123")).Returns("hashed");
        User? added = null;
        _users.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((u, _) => added = u);

        var result = await CreateSut().CreateUserAsync(ValidInput("teacher"));

        added.Should().NotBeNull();
        added!.Email.Should().Be("teacher.new@example.com");
        added.FullName.Should().Be("Nguyễn Văn A");
        added.Phone.Should().Be("0901234567");
        added.PasswordHash.Should().Be("hashed");
        added.Status.Should().Be(nameof(UserStatus.Active));
        added.EmailVerified.Should().BeFalse();
        _auth.Verify(a => a.RequestEmailVerificationAsync(
            It.Is<RequestEmailVerificationInput>(i => i.Email == "teacher.new@example.com"),
            It.IsAny<CancellationToken>()), Times.Once);
        added.TeacherProfile.Should().NotBeNull();
        added.StudentProfile.Should().BeNull();
        result.RoleName.Should().Be(RoleNames.Teacher);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateUser_Student_CreatesStudentProfile()
    {
        _users.Setup(r => r.GetRoleByNameAsync(RoleNames.Student, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Role { RoleId = RoleNames.StudentRoleId, RoleName = RoleNames.Student });
        User? added = null;
        _users.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((u, _) => added = u);

        await CreateSut().CreateUserAsync(ValidInput(RoleNames.Student));

        added!.StudentProfile.Should().NotBeNull();
        added.TeacherProfile.Should().BeNull();
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("")]
    [InlineData("Parent")]
    public async Task CreateUser_RoleNotTeacherOrStudent_ThrowsBadRequest(string role)
    {
        var act = () => CreateSut().CreateUserAsync(ValidInput(role));

        await act.Should().ThrowAsync<BadRequestException>();
        _users.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    [InlineData("a b@example.com")]
    public async Task CreateUser_InvalidEmail_ThrowsBadRequest(string email)
    {
        var act = () => CreateSut().CreateUserAsync(ValidInput() with { Email = email });

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task CreateUser_ShortPassword_ThrowsBadRequest()
    {
        var act = () => CreateSut().CreateUserAsync(ValidInput() with { Password = "short" });

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task CreateUser_DuplicateEmail_ThrowsConflict()
    {
        _users.Setup(r => r.GetByEmailAsync("teacher.new@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User());

        var act = () => CreateSut().CreateUserAsync(ValidInput());

        await act.Should().ThrowAsync<ConflictException>();
        _users.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static User TeacherUser()
    {
        var user = new User { UserId = Guid.NewGuid(), RoleId = RoleNames.TeacherRoleId, Role = new Role { RoleName = RoleNames.Teacher }, Status = "Active" };
        user.TeacherProfile = new TeacherProfile { UserId = user.UserId };
        return user;
    }

    private static User StudentUser()
    {
        var user = new User { UserId = Guid.NewGuid(), RoleId = RoleNames.StudentRoleId, Role = new Role { RoleName = RoleNames.Student }, Status = "Active" };
        user.StudentProfile = new StudentProfile { UserId = user.UserId };
        return user;
    }

    // ---- Review NeedsReview subscription orders ----

    private SubscriptionOrder NeedsReviewOrder(string reason = "LATE_PAYMENT")
    {
        var order = new SubscriptionOrder
        {
            TeacherId = Guid.NewGuid(),
            PlanCode = ServicePlanCode.Monthly,
            AmountVnd = 99_000,
            DurationMonths = 1,
            AllowsAi = true,
            Status = SubscriptionOrderStatus.NeedsReview,
            ReviewReason = reason,
            ExpiresAt = Now.AddDays(-1),
        };
        order.Payments.Add(new SubscriptionPayment
        {
            SubscriptionOrderId = order.SubscriptionOrderId, Reference = "FT1", AmountVnd = 99_000, Currency = "VND",
            PaidAt = Now.AddHours(-3),
        });
        _orders.Setup(r => r.GetAsync(order.SubscriptionOrderId, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        return order;
    }

    [Fact]
    public async Task ApproveOrder_NeedsReview_GrantsSubscriptionAfterExistingPeriod()
    {
        var order = NeedsReviewOrder();
        var existingEnd = Now.AddDays(10);
        _teacherSubscriptions.Setup(r => r.GetUpcomingAsync(order.TeacherId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TeacherSubscription> { new() { TeacherId = order.TeacherId, StartsAt = Now.AddDays(-20), EndsAt = existingEnd } });
        TeacherSubscription? granted = null;
        _teacherSubscriptions.Setup(r => r.Add(It.IsAny<TeacherSubscription>())).Callback<TeacherSubscription>(s => granted = s);

        var result = await CreateSut().ApproveSubscriptionOrderAsync(order.SubscriptionOrderId);

        result.Should().BeTrue();
        order.Status.Should().Be(SubscriptionOrderStatus.Paid);
        order.PaidAt.Should().Be(Now.AddHours(-3));
        order.ReviewReason.Should().Be("ADMIN_APPROVED:LATE_PAYMENT");
        granted.Should().NotBeNull();
        granted!.StartsAt.Should().Be(existingEnd);
        granted.EndsAt.Should().Be(existingEnd.AddMonths(1));
        granted.AllowsAi.Should().BeTrue();
        _teacherSubscriptions.Verify(r => r.LockTeacherAsync(order.TeacherId, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RejectOrder_NeedsReview_MarksRejectedWithoutGrant()
    {
        var order = NeedsReviewOrder("PAYMENT_AMOUNT_MISMATCH");

        var result = await CreateSut().RejectSubscriptionOrderAsync(order.SubscriptionOrderId);

        result.Should().BeTrue();
        order.Status.Should().Be(SubscriptionOrderStatus.Rejected);
        order.ReviewReason.Should().Be("ADMIN_REJECTED:PAYMENT_AMOUNT_MISMATCH");
        _teacherSubscriptions.Verify(r => r.Add(It.IsAny<TeacherSubscription>()), Times.Never);
    }

    [Theory]
    [InlineData(SubscriptionOrderStatus.Paid)]
    [InlineData(SubscriptionOrderStatus.Pending)]
    [InlineData(SubscriptionOrderStatus.Rejected)]
    public async Task ReviewOrder_NotNeedsReview_ThrowsConflict(SubscriptionOrderStatus status)
    {
        var order = NeedsReviewOrder();
        order.Status = status;

        var approve = () => CreateSut().ApproveSubscriptionOrderAsync(order.SubscriptionOrderId);
        var reject = () => CreateSut().RejectSubscriptionOrderAsync(order.SubscriptionOrderId);

        await approve.Should().ThrowAsync<ConflictException>();
        await reject.Should().ThrowAsync<ConflictException>();
        _teacherSubscriptions.Verify(r => r.Add(It.IsAny<TeacherSubscription>()), Times.Never);
        order.Status.Should().Be(status);
    }

    [Fact]
    public async Task ReviewOrder_NotFound_ReturnsFalse()
    {
        var result = await CreateSut().ApproveSubscriptionOrderAsync(Guid.NewGuid());

        result.Should().BeFalse();
    }
}
