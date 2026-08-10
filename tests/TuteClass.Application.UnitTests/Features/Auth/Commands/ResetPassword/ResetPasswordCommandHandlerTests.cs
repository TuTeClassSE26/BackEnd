using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.Commands.ResetPassword;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.ResetPassword;

public sealed class ResetPasswordCommandHandlerTests
{
    [Fact]
    public async Task Handle_InvalidToken_ThrowsBadRequest()
    {
        var tokens = new Mock<IUserTokenRepository>();
        tokens.Setup(x => x.GetActiveByHashAsync(
                "hashed-token",
                UserTokenTypes.PasswordReset,
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserToken?)null);

        var handler = CreateHandler(tokens.Object, Mock.Of<IUserRepository>());

        var act = () => handler.Handle(new ResetPasswordCommand("raw-token", "newpassword"), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*invalid or expired*");
    }

    [Fact]
    public async Task Handle_ValidToken_UpdatesPasswordMarksTokenUsedAndRevokesRefreshTokens()
    {
        var now = new DateTime(2026, 8, 10, 10, 0, 0, DateTimeKind.Utc);
        var user = new User { UserId = Guid.NewGuid(), Email = "student@test.com", FullName = "Student" };
        var token = UserToken.Create(user.UserId, UserTokenTypes.PasswordReset, "hashed-token", now.AddMinutes(30));
        token.User = user;

        var refreshTokens = new List<RefreshToken>
        {
            new() { UserId = user.UserId, TokenHash = "refresh-1", ExpiresAt = now.AddDays(7) }
        };

        var tokens = new Mock<IUserTokenRepository>();
        tokens.Setup(x => x.GetActiveByHashAsync(
                "hashed-token",
                UserTokenTypes.PasswordReset,
                now,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetActiveRefreshTokensAsync(user.UserId, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(refreshTokens);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var passwordHasher = new Mock<IPasswordHasher>();
        passwordHasher.Setup(x => x.Hash("newpassword")).Returns("new-hash");

        var handler = CreateHandler(tokens.Object, users.Object, uow.Object, now, passwordHasher.Object);

        await handler.Handle(new ResetPasswordCommand("raw-token", "newpassword"), CancellationToken.None);

        user.PasswordHash.Should().Be("new-hash");
        user.Provider.Should().Be("Local");
        token.UsedAt.Should().Be(now);
        refreshTokens.Should().OnlyContain(t => t.RevokedAt == now);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static ResetPasswordCommandHandler CreateHandler(
        IUserTokenRepository tokens,
        IUserRepository users,
        IUnitOfWork? uow = null,
        DateTime? now = null,
        IPasswordHasher? passwordHasher = null)
    {
        var tokenHasher = new Mock<ITokenHasher>();
        tokenHasher.Setup(x => x.Hash("raw-token")).Returns("hashed-token");

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now ?? DateTime.UtcNow);

        return new ResetPasswordCommandHandler(
            tokens,
            users,
            uow ?? Mock.Of<IUnitOfWork>(),
            tokenHasher.Object,
            passwordHasher ?? Mock.Of<IPasswordHasher>(),
            dateTime.Object,
            NullLogger<ResetPasswordCommandHandler>.Instance);
    }
}
