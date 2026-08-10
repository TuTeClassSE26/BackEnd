using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Application.Features.Auth.Commands.ForgotPassword;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.ForgotPassword;

public sealed class ForgotPasswordCommandHandlerTests
{
    [Fact]
    public async Task Handle_UserDoesNotExist_DoesNotSendEmailOrCreateToken()
    {
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync("missing@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var tokens = new Mock<IUserTokenRepository>();
        var emails = new Mock<IEmailSender>();

        var handler = CreateHandler(users.Object, tokens.Object, emailSender: emails.Object);

        await handler.Handle(new ForgotPasswordCommand("missing@test.com"), CancellationToken.None);

        tokens.Verify(x => x.AddAsync(It.IsAny<UserToken>(), It.IsAny<CancellationToken>()), Times.Never);
        emails.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GoogleOnlyUser_DoesNotCreateLocalPasswordResetToken()
    {
        var user = new User
        {
            UserId = Guid.NewGuid(),
            FullName = "Google User",
            Email = "google@test.com",
            Provider = "Google",
            PasswordHash = null
        };
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var tokens = new Mock<IUserTokenRepository>();
        var emails = new Mock<IEmailSender>();
        var handler = CreateHandler(users.Object, tokens.Object, emailSender: emails.Object);

        await handler.Handle(new ForgotPasswordCommand(user.Email), CancellationToken.None);

        tokens.Verify(x => x.AddAsync(It.IsAny<UserToken>(), It.IsAny<CancellationToken>()), Times.Never);
        emails.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ExistingUser_CreatesTokenAndSendsResetEmail()
    {
        var user = new User
        {
            UserId = Guid.NewGuid(),
            FullName = "Student One",
            Email = "student@test.com"
        };

        var now = new DateTime(2026, 8, 10, 10, 0, 0, DateTimeKind.Utc);
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var tokens = new Mock<IUserTokenRepository>();
        var emails = new Mock<IEmailSender>();
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = CreateHandler(users.Object, tokens.Object, uow.Object, now, emails.Object);

        await handler.Handle(new ForgotPasswordCommand(user.Email), CancellationToken.None);

        tokens.Verify(x => x.RevokeActiveTokensAsync(
            user.UserId,
            UserTokenTypes.PasswordReset,
            now,
            It.IsAny<CancellationToken>()), Times.Once);

        tokens.Verify(x => x.AddAsync(
            It.Is<UserToken>(t =>
                t.UserId == user.UserId
                && t.TokenType == UserTokenTypes.PasswordReset
                && t.TokenHash == "hashed-token"
                && t.ExpiresAt == now.AddMinutes(30)),
            It.IsAny<CancellationToken>()), Times.Once);

        tokens.Verify(x => x.AddAsync(
            It.Is<UserToken>(t => t.TokenHash != "raw-token"),
            It.IsAny<CancellationToken>()), Times.Once);

        emails.Verify(x => x.SendAsync(
            It.Is<EmailMessage>(m =>
                m.To.Single().Email == user.Email
                && m.Subject.Contains("Reset")
                && m.HtmlBody.Contains("https://app.test/reset?token=raw-token")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private static ForgotPasswordCommandHandler CreateHandler(
        IUserRepository users,
        IUserTokenRepository tokens,
        IUnitOfWork? uow = null,
        DateTime? now = null,
        IEmailSender? emailSender = null)
    {
        var tokenGenerator = new Mock<ISecureTokenGenerator>();
        tokenGenerator.Setup(x => x.GenerateToken(It.IsAny<int>())).Returns("raw-token");

        var tokenHasher = new Mock<ITokenHasher>();
        tokenHasher.Setup(x => x.Hash("raw-token")).Returns("hashed-token");

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now ?? DateTime.UtcNow);

        var linkBuilder = new Mock<IAuthLinkBuilder>();
        linkBuilder.Setup(x => x.BuildPasswordResetLink("raw-token"))
            .Returns("https://app.test/reset?token=raw-token");

        return new ForgotPasswordCommandHandler(
            users,
            tokens,
            uow ?? Mock.Of<IUnitOfWork>(),
            tokenGenerator.Object,
            tokenHasher.Object,
            dateTime.Object,
            emailSender ?? Mock.Of<IEmailSender>(),
            linkBuilder.Object,
            NullLogger<ForgotPasswordCommandHandler>.Instance);
    }
}
