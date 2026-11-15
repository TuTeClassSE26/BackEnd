using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Admin;
using TuteClass.Application.Services.Admin.Models;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Admin;

public sealed class AdminServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 14, 8, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IClassRepository> _classes = new();
    private readonly Mock<ISubjectRepository> _subjects = new();
    private readonly Mock<ISubscriptionOrderRepository> _orders = new();
    private readonly Mock<ITeacherSubscriptionRepository> _teacherSubscriptions = new();
    private readonly Mock<IAiRequestRepository> _aiRequests = new();
    private readonly Mock<IPasswordHasher> _passwordHasher = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ICurrentUser> _currentUser = new();
    private readonly Mock<IDateTime> _clock = new();
    private readonly Guid _adminId = Guid.NewGuid();

    public AdminServiceTests()
    {
        _clock.SetupGet(c => c.UtcNow).Returns(Now);
        _currentUser.SetupGet(c => c.UserId).Returns(_adminId);
        _unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<IApplicationTransaction>());
        _users.Setup(r => r.GetActiveRefreshTokensAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RefreshToken>());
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
        _clock.Object);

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

        var result = await CreateSut().GetOverviewAsync();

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
    [InlineData("short")]
    [InlineData("       ")]
    public async Task ResetPassword_TooShort_ThrowsBadRequest(string password)
    {
        var act = () => CreateSut().ResetUserPasswordAsync(Guid.NewGuid(), password);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task ResetPassword_HashesPasswordAndRevokesSessions()
    {
        var user = new User { UserId = Guid.NewGuid(), PasswordHash = "old" };
        var token = new RefreshToken { UserId = user.UserId };
        _users.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _users.Setup(r => r.GetActiveRefreshTokensAsync(user.UserId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RefreshToken> { token });
        _passwordHasher.Setup(h => h.Hash("NewPassword1")).Returns("hashed");

        var result = await CreateSut().ResetUserPasswordAsync(user.UserId, "NewPassword1");

        result.Should().BeTrue();
        user.PasswordHash.Should().Be("hashed");
        token.RevokedAt.Should().Be(Now);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetUsers_InvalidPaging_ThrowsBadRequest()
    {
        var act = () => CreateSut().GetUsersAsync(0, 10, null, null, null);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    // ---- Create user ----

    private static AdminCreateUserInput ValidInput(string role = RoleNames.Teacher) =>
        new("  Nguyễn Văn A ", " Teacher.New@Example.com ", "Password123", role, " 0901234567 ");

    [Fact]
    public async Task CreateUser_Teacher_CreatesVerifiedActiveAccountWithTeacherProfile()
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
        added.EmailVerified.Should().BeTrue();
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

    // ---- Delete user ----

    [Fact]
    public async Task DeleteUser_Self_ThrowsBadRequest()
    {
        var act = () => CreateSut().DeleteUserAsync(_adminId);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task DeleteUser_NotFound_ReturnsFalse()
    {
        var result = await CreateSut().DeleteUserAsync(Guid.NewGuid());

        result.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteUser_Admin_ThrowsBadRequest()
    {
        var user = new User { UserId = Guid.NewGuid(), RoleId = RoleNames.AdminRoleId, Role = new Role { RoleName = RoleNames.Admin } };
        _users.Setup(r => r.GetForAdminUpdateAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var act = () => CreateSut().DeleteUserAsync(user.UserId);

        await act.Should().ThrowAsync<BadRequestException>();
        user.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteUser_TeacherWithOpenClasses_ThrowsConflict()
    {
        var user = TeacherUser();
        _users.Setup(r => r.GetForAdminUpdateAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _classes.Setup(r => r.CountOpenClassesByTeacherAsync(user.TeacherProfile!.TeacherId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);

        var act = () => CreateSut().DeleteUserAsync(user.UserId);

        await act.Should().ThrowAsync<ConflictException>();
        user.IsDeleted.Should().BeFalse();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteUser_StudentInActiveClass_ThrowsConflict()
    {
        var user = StudentUser();
        _users.Setup(r => r.GetForAdminUpdateAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _classes.Setup(r => r.GetClassCountByStudentAsync(user.StudentProfile!.StudentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var act = () => CreateSut().DeleteUserAsync(user.UserId);

        await act.Should().ThrowAsync<ConflictException>();
        user.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteUser_Teacher_SoftDeletesUserAndProfileAndRevokesSessions()
    {
        var user = TeacherUser();
        var token = new RefreshToken { UserId = user.UserId };
        _users.Setup(r => r.GetForAdminUpdateAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _users.Setup(r => r.GetActiveRefreshTokensAsync(user.UserId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RefreshToken> { token });

        var result = await CreateSut().DeleteUserAsync(user.UserId);

        result.Should().BeTrue();
        user.IsDeleted.Should().BeTrue();
        user.Status.Should().Be(nameof(UserStatus.Inactive));
        user.TeacherProfile!.IsDeleted.Should().BeTrue();
        token.RevokedAt.Should().Be(Now);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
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
