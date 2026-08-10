using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.Commands.ResetPassword;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.ResetPassword;

public sealed class ResetPasswordCommandHandlerTests
{
    private static readonly DateTime UtcNow =
        new(2026, 8, 10, 10, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IUserTokenRepository> tokens = new();
    private readonly Mock<ITokenHasher> tokenHasher = new();
    private readonly Mock<IPasswordHasher> passwordHasher = new();
    private readonly Mock<IDateTime> dateTime = new();
    private readonly Mock<ICurrentUser> currentUser = new();
    private readonly Mock<ILogger<ResetPasswordCommandHandler>> logger = new();

    public ResetPasswordCommandHandlerTests()
    {
        tokenHasher.Setup(x => x.Hash("raw-token")).Returns("hashed-token");
        passwordHasher.Setup(x => x.Hash("NewPassword123")).Returns("new-password-hash");
        dateTime.Setup(x => x.UtcNow).Returns(UtcNow);
        currentUser.Setup(x => x.IpAddress).Returns("127.0.0.1");
    }

    [Fact]
    public async Task Handle_ValidToken_UsesAtomicResetOperation()
    {
        var token = CreateActiveToken();
        SetupActiveToken(token);
        tokens.Setup(x => x.TryResetPasswordAsync(
                token.UserTokenId,
                "hashed-token",
                "new-password-hash",
                UtcNow,
                "127.0.0.1",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await CreateHandler().Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        tokens.Verify(x => x.TryResetPasswordAsync(
            token.UserTokenId,
            "hashed-token",
            "new-password-hash",
            UtcNow,
            "127.0.0.1",
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_InvalidToken_RejectsWithoutHashingPassword()
    {
        SetupMissingToken();

        var act = () => CreateHandler().Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Password reset token is invalid or expired.");
        passwordHasher.Verify(x => x.Hash(It.IsAny<string>()), Times.Never);
        tokens.Verify(x => x.TryResetPasswordAsync(
            It.IsAny<Guid>(),
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<DateTime>(),
            It.IsAny<string?>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ExpiredToken_RejectsAsInvalid()
    {
        SetupMissingToken();

        var act = () => CreateHandler().Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*invalid or expired*");
    }

    [Fact]
    public async Task Handle_ConsumedToken_RejectsAsInvalid()
    {
        SetupMissingToken();

        var act = () => CreateHandler().Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*invalid or expired*");
    }

    [Fact]
    public async Task Handle_RaceLoser_RejectsWhenAtomicConsumeReturnsFalse()
    {
        var token = CreateActiveToken();
        SetupActiveToken(token);
        tokens.Setup(x => x.TryResetPasswordAsync(
                token.UserTokenId,
                "hashed-token",
                "new-password-hash",
                UtcNow,
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var act = () => CreateHandler().Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*invalid or expired*");
    }

    [Fact]
    public async Task Handle_SequentialReplay_RejectsSecondAttempt()
    {
        var token = CreateActiveToken();
        SetupActiveToken(token);
        tokens.SetupSequence(x => x.TryResetPasswordAsync(
                token.UserTokenId,
                "hashed-token",
                "new-password-hash",
                UtcNow,
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true)
            .ReturnsAsync(false);

        var handler = CreateHandler();
        await handler.Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        var replay = () => handler.Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        await replay.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Handle_GoogleOnlyAccount_DoesNotCreateLocalCredential()
    {
        var token = CreateActiveToken(provider: "Google", passwordHash: null);
        SetupActiveToken(token);

        var act = () => CreateHandler().Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*invalid or expired*");
        passwordHasher.Verify(x => x.Hash(It.IsAny<string>()), Times.Never);
        tokens.Verify(x => x.TryResetPasswordAsync(
            It.IsAny<Guid>(),
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<DateTime>(),
            It.IsAny<string?>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_PersistenceFailure_PropagatesWithoutReportingSuccess()
    {
        var token = CreateActiveToken();
        SetupActiveToken(token);
        tokens.Setup(x => x.TryResetPasswordAsync(
                token.UserTokenId,
                "hashed-token",
                "new-password-hash",
                UtcNow,
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Persistence failed"));

        var act = () => CreateHandler().Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Persistence failed");
        logger.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_Success_DoesNotLogRawTokenOrPassword()
    {
        var token = CreateActiveToken();
        SetupActiveToken(token);
        tokens.Setup(x => x.TryResetPasswordAsync(
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await CreateHandler().Handle(
            new ResetPasswordCommand("raw-token", "NewPassword123"),
            CancellationToken.None);

        logger.Invocations.SelectMany(invocation => invocation.Arguments)
            .Select(argument => argument?.ToString() ?? string.Empty)
            .Should().NotContain(value =>
                value.Contains("raw-token", StringComparison.Ordinal) ||
                value.Contains("NewPassword123", StringComparison.Ordinal));
    }

    private ResetPasswordCommandHandler CreateHandler()
    {
        return new ResetPasswordCommandHandler(
            tokens.Object,
            tokenHasher.Object,
            passwordHasher.Object,
            dateTime.Object,
            currentUser.Object,
            logger.Object);
    }

    private void SetupActiveToken(UserToken token)
    {
        tokens.Setup(x => x.GetActiveByHashAsync(
                "hashed-token",
                UserTokenTypes.PasswordReset,
                UtcNow,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);
    }

    private void SetupMissingToken()
    {
        tokens.Setup(x => x.GetActiveByHashAsync(
                "hashed-token",
                UserTokenTypes.PasswordReset,
                UtcNow,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserToken?)null);
    }

    private static UserToken CreateActiveToken(
        string provider = "Local",
        string? passwordHash = "old-password-hash")
    {
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "student@test.com",
            FullName = "Student",
            Provider = provider,
            PasswordHash = passwordHash
        };

        var token = UserToken.Create(
            user.UserId,
            UserTokenTypes.PasswordReset,
            "hashed-token",
            UtcNow.AddMinutes(30));
        token.User = user;

        return token;
    }
}
