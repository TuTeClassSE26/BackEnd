using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Application.Features.Auth.Commands.GoogleLogin;
using TuteClass.Domain.Entities.Users;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.GoogleLogin;

public sealed class GoogleLoginCommandHandlerTests
{
    private static readonly DateTime UtcNow =
        new(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IUserRepository> users = new();
    private readonly Mock<IUnitOfWork> unitOfWork = new();
    private readonly Mock<IGoogleOAuthService> google = new();
    private readonly Mock<ITokenService> tokens = new();
    private readonly Mock<IDateTime> dateTime = new();
    private readonly Mock<ICurrentUser> currentUser = new();

    public GoogleLoginCommandHandlerTests()
    {
        dateTime.Setup(x => x.UtcNow).Returns(UtcNow);
        currentUser.Setup(x => x.IpAddress).Returns("127.0.0.1");
        tokens.Setup(x => x.RefreshTokenExpirationDays).Returns(7);
    }

    [Fact]
    public async Task Handle_VerifiedNewGoogleUser_CreatesStudentAndReturnsTokenPair()
    {
        var googleUser = new GoogleUserInfo(
            "google-id",
            "Student@Test.com",
            true,
            "Google Student",
            "https://images.test/avatar.png");
        var role = new Role { RoleId = 3, RoleName = "Student" };
        google.Setup(x => x.VerifyIdTokenAsync("id-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(googleUser);
        users.Setup(x => x.GetByGoogleIdAsync("google-id", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        users.Setup(x => x.GetByEmailAsync("student@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        users.Setup(x => x.GetRoleByNameAsync("Student", It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);
        tokens.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), "Student"))
            .Returns(new AccessTokenResult("access-token", UtcNow.AddMinutes(15)));
        tokens.Setup(x => x.GenerateRefreshToken()).Returns("raw-refresh-token");
        tokens.Setup(x => x.HashRefreshToken("raw-refresh-token")).Returns("refresh-hash");

        var result = await CreateHandler().Handle(
            new GoogleLoginCommand("id-token"),
            CancellationToken.None);

        result.AccessToken.Should().Be("access-token");
        result.RefreshToken.Should().Be("raw-refresh-token");
        result.User.Email.Should().Be("student@test.com");
        result.User.RoleName.Should().Be("Student");
        users.Verify(x => x.AddAsync(
            It.Is<User>(user =>
                user.Provider == "Google" &&
                user.EmailVerified &&
                user.PasswordHash == null &&
                user.StudentProfile != null),
            It.IsAny<CancellationToken>()), Times.Once);
        users.Verify(x => x.AddRefreshTokenAsync(
            It.Is<RefreshTokenEntity>(token =>
                token.TokenHash == "refresh-hash" &&
                token.CreatedByIp == "127.0.0.1"),
            It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_UnverifiedGoogleEmail_RejectsWithoutIssuingTokens()
    {
        google.Setup(x => x.VerifyIdTokenAsync("id-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleUserInfo(
                "google-id",
                "student@test.com",
                false,
                "Student",
                null));

        var act = () => CreateHandler().Handle(
            new GoogleLoginCommand("id-token"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*verified*");
        tokens.Verify(
            x => x.GenerateAccessToken(It.IsAny<User>(), It.IsAny<string>()),
            Times.Never);
        users.Verify(
            x => x.AddRefreshTokenAsync(It.IsAny<RefreshTokenEntity>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_InactiveExistingUser_RejectsWithoutIssuingTokens()
    {
        var googleUser = new GoogleUserInfo(
            "google-id",
            "student@test.com",
            true,
            "Student",
            null);
        var user = new User
        {
            UserId = Guid.NewGuid(),
            RoleId = 3,
            Email = googleUser.Email,
            Status = "Banned",
            Provider = "Google"
        };
        google.Setup(x => x.VerifyIdTokenAsync("id-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(googleUser);
        users.Setup(x => x.GetByGoogleIdAsync("google-id", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var act = () => CreateHandler().Handle(
            new GoogleLoginCommand("id-token"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*inactive or banned*");
        tokens.Verify(
            x => x.GenerateAccessToken(It.IsAny<User>(), It.IsAny<string>()),
            Times.Never);
    }

    private GoogleLoginCommandHandler CreateHandler()
    {
        return new GoogleLoginCommandHandler(
            users.Object,
            unitOfWork.Object,
            google.Object,
            tokens.Object,
            dateTime.Object,
            currentUser.Object,
            NullLogger<GoogleLoginCommandHandler>.Instance);
    }
}
