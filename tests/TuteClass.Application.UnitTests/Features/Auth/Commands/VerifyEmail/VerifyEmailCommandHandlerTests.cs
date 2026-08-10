using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.Commands.VerifyEmail;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.VerifyEmail;

public sealed class VerifyEmailCommandHandlerTests
{
    [Fact]
    public async Task Handle_InvalidToken_ThrowsBadRequest()
    {
        var tokens = new Mock<IUserTokenRepository>();
        tokens.Setup(x => x.GetActiveByHashAsync(
                "hashed-token",
                UserTokenTypes.EmailVerification,
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserToken?)null);

        var handler = CreateHandler(tokens.Object);

        var act = () => handler.Handle(new VerifyEmailCommand("raw-token"), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*invalid or expired*");
    }

    [Fact]
    public async Task Handle_ValidToken_VerifiesEmailAndMarksTokenUsed()
    {
        var now = new DateTime(2026, 8, 10, 10, 0, 0, DateTimeKind.Utc);
        var user = new User { UserId = Guid.NewGuid(), Email = "student@test.com", FullName = "Student" };
        var token = UserToken.Create(user.UserId, UserTokenTypes.EmailVerification, "hashed-token", now.AddHours(1));
        token.User = user;

        var tokens = new Mock<IUserTokenRepository>();
        tokens.Setup(x => x.GetActiveByHashAsync(
                "hashed-token",
                UserTokenTypes.EmailVerification,
                now,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = CreateHandler(tokens.Object, uow.Object, now);

        await handler.Handle(new VerifyEmailCommand("raw-token"), CancellationToken.None);

        user.EmailVerified.Should().BeTrue();
        token.UsedAt.Should().Be(now);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static VerifyEmailCommandHandler CreateHandler(
        IUserTokenRepository tokens,
        IUnitOfWork? uow = null,
        DateTime? now = null)
    {
        var tokenHasher = new Mock<ITokenHasher>();
        tokenHasher.Setup(x => x.Hash("raw-token")).Returns("hashed-token");

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now ?? DateTime.UtcNow);

        return new VerifyEmailCommandHandler(
            tokens,
            uow ?? Mock.Of<IUnitOfWork>(),
            tokenHasher.Object,
            dateTime.Object,
            NullLogger<VerifyEmailCommandHandler>.Instance);
    }
}
