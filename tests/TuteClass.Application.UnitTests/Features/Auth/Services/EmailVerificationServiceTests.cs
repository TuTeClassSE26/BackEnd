using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Application.Features.Auth.Services;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Auth.Services;

public sealed class EmailVerificationServiceTests
{
    [Fact]
    public async Task SendVerificationEmailAsync_CreatesTokenAndSendsVerificationEmail()
    {
        var now = new DateTime(2026, 8, 10, 10, 0, 0, DateTimeKind.Utc);
        var user = new User
        {
            UserId = Guid.NewGuid(),
            FullName = "Student One",
            Email = "student@test.com"
        };

        var tokens = new Mock<IUserTokenRepository>();
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var tokenGenerator = new Mock<ISecureTokenGenerator>();
        tokenGenerator.Setup(x => x.GenerateToken(It.IsAny<int>())).Returns("raw-token");

        var tokenHasher = new Mock<ITokenHasher>();
        tokenHasher.Setup(x => x.Hash("raw-token")).Returns("hashed-token");

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var emails = new Mock<IEmailSender>();
        var links = new Mock<IAuthLinkBuilder>();
        links.Setup(x => x.BuildEmailVerificationLink("raw-token"))
            .Returns("https://app.test/verify?token=raw-token");

        var service = new EmailVerificationService(
            tokens.Object,
            uow.Object,
            tokenGenerator.Object,
            tokenHasher.Object,
            dateTime.Object,
            emails.Object,
            links.Object);

        await service.SendVerificationEmailAsync(user, CancellationToken.None);

        tokens.Verify(x => x.RevokeActiveTokensAsync(
            user.UserId,
            UserTokenTypes.EmailVerification,
            now,
            It.IsAny<CancellationToken>()), Times.Once);

        tokens.Verify(x => x.AddAsync(
            It.Is<UserToken>(t =>
                t.UserId == user.UserId
                && t.TokenType == UserTokenTypes.EmailVerification
                && t.TokenHash == "hashed-token"
                && t.ExpiresAt == now.AddHours(1)),
            It.IsAny<CancellationToken>()), Times.Once);

        emails.Verify(x => x.SendAsync(
            It.Is<EmailMessage>(m =>
                m.To.Single().Email == user.Email
                && m.To.Single().Name == user.FullName
                && m.Subject.Contains("Verify")
                && m.HtmlBody.Contains("https://app.test/verify?token=raw-token")),
            It.IsAny<CancellationToken>()), Times.Once);

        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
