using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Admin;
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
    }

    private AdminService CreateSut() => new(
        _users.Object,
        _classes.Object,
        _subjects.Object,
        _orders.Object,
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
}
