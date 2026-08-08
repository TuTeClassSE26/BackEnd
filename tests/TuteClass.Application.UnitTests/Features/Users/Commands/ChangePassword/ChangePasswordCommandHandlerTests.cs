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

public sealed class ChangePasswordCommandHandlerTests
{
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
        IPasswordHasher hasher)
    {
        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        return new ChangePasswordCommandHandler(
            users,
            uow,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            hasher,
            dateTime.Object,
            NullLogger<ChangePasswordCommandHandler>.Instance);
    }
}
