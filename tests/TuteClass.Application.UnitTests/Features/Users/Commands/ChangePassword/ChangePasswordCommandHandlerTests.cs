using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Commands.ChangePassword;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Users.Commands.ChangePassword;

/// <summary>Unit tests cho ChangePasswordCommandHandler (đổi mật khẩu).</summary>
public sealed class ChangePasswordCommandHandlerTests
{
    /// <summary>
    /// Trường hợp: chưa đăng nhập.
    /// Kết quả: UnauthorizedException.
    /// </summary>
    [Fact]
    public async Task Handle_Unauthenticated_ThrowsUnauthorized()
    {
        var handler = CreateHandler(
            Mock.Of<IUserRepository>(),
            Mock.Of<IUnitOfWork>(),
            Guid.NewGuid(),
            Mock.Of<IPasswordHasher>(),
            authenticated: false);

        var act = () => handler.Handle(new ChangePasswordCommand("old", "newpassword"), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    /// <summary>
    /// Trường hợp: đã auth nhưng user không tồn tại.
    /// Kết quả: NotFoundException.
    /// </summary>
    [Fact]
    public async Task Handle_UserNotFound_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        var handler = CreateHandler(users.Object, Mock.Of<IUnitOfWork>(), userId, Mock.Of<IPasswordHasher>());

        var act = () => handler.Handle(new ChangePasswordCommand("old", "newpassword"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    /// <summary>
    /// Trường hợp: tài khoản Google / PasswordHash = null (không có mật khẩu local).
    /// Kết quả: BadRequestException ("no local password").
    /// </summary>
    [Fact]
    public async Task Handle_NullPasswordHash_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "G",
            Email = "g@test.com",
            PasswordHash = null,
            Provider = "google",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var handler = CreateHandler(users.Object, Mock.Of<IUnitOfWork>(), userId, Mock.Of<IPasswordHasher>());

        var act = () => handler.Handle(new ChangePasswordCommand("old", "newpassword"), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*no local password*");
    }

    /// <summary>
    /// Trường hợp: PasswordHash chỉ chứa khoảng trắng.
    /// Kết quả: BadRequestException ("no local password") — coi như không có mật khẩu local.
    /// </summary>
    [Fact]
    public async Task Handle_WhitespacePasswordHash_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "G",
            Email = "g@test.com",
            PasswordHash = "   ",
            Provider = "google",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var handler = CreateHandler(users.Object, Mock.Of<IUnitOfWork>(), userId, Mock.Of<IPasswordHasher>());

        var act = () => handler.Handle(new ChangePasswordCommand("old", "newpassword"), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*no local password*");
    }

    /// <summary>
    /// Trường hợp: mật khẩu hiện tại đúng; có 2 refresh token đang active.
    /// Kết quả: PasswordHash = hash mới; mọi token bị set RevokedAt; SaveChanges 1 lần.
    /// </summary>
    [Fact]
    public async Task Handle_ValidPassword_UpdatesHashAndRevokesAllTokens()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "A",
            Email = "a@test.com",
            PasswordHash = "old-hash",
            Provider = "local",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var now = new DateTime(2026, 8, 8, 12, 0, 0, DateTimeKind.Utc);
        var tokens = new List<RefreshToken>
        {
            new() { UserId = userId, TokenHash = "t1", ExpiresAt = now.AddDays(7) },
            new() { UserId = userId, TokenHash = "t2", ExpiresAt = now.AddDays(7) }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        users
            .Setup(x => x.GetActiveRefreshTokensAsync(userId, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Verify("old", "old-hash")).Returns(true);
        hasher.Setup(x => x.Hash("newpassword")).Returns("new-hash");

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var handler = new ChangePasswordCommandHandler(
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            hasher.Object,
            dateTime.Object,
            NullLogger<ChangePasswordCommandHandler>.Instance);

        await handler.Handle(new ChangePasswordCommand("old", "newpassword"), CancellationToken.None);

        user.PasswordHash.Should().Be("new-hash");
        tokens.Should().OnlyContain(t => t.RevokedAt == now);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Trường hợp: đổi mật khẩu thành công nhưng không có refresh token active.
    /// Kết quả: vẫn cập nhật hash và SaveChanges (không lỗi).
    /// </summary>
    [Fact]
    public async Task Handle_ValidPassword_NoActiveTokens_StillSaves()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "A",
            Email = "a@test.com",
            PasswordHash = "old-hash",
            Provider = "local",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var now = new DateTime(2026, 8, 8, 12, 0, 0, DateTimeKind.Utc);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        users
            .Setup(x => x.GetActiveRefreshTokensAsync(userId, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Verify("old", "old-hash")).Returns(true);
        hasher.Setup(x => x.Hash("newpassword")).Returns("new-hash");

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var handler = new ChangePasswordCommandHandler(
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            hasher.Object,
            dateTime.Object,
            NullLogger<ChangePasswordCommandHandler>.Instance);

        await handler.Handle(new ChangePasswordCommand("old", "newpassword"), CancellationToken.None);

        user.PasswordHash.Should().Be("new-hash");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Trường hợp: current password sai (Verify = false).
    /// Kết quả: BadRequestException ("incorrect"); không đổi hash.
    /// </summary>
    [Fact]
    public async Task Handle_WrongCurrentPassword_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "A",
            Email = "a@test.com",
            PasswordHash = "hash",
            Provider = "local",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var handler = CreateHandler(users.Object, Mock.Of<IUnitOfWork>(), userId, hasher.Object);

        var act = () => handler.Handle(new ChangePasswordCommand("wrong", "newpassword"), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*incorrect*");
    }

    private static ChangePasswordCommandHandler CreateHandler(
        IUserRepository users,
        IUnitOfWork uow,
        Guid userId,
        IPasswordHasher hasher,
        bool authenticated = true)
    {
        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        var currentUser = authenticated
            ? MockCurrentUser.CreateAuthenticated(userId).Object
            : MockCurrentUser.CreateAnonymous().Object;

        return new ChangePasswordCommandHandler(
            users,
            uow,
            currentUser,
            hasher,
            dateTime.Object,
            NullLogger<ChangePasswordCommandHandler>.Instance);
    }
}
