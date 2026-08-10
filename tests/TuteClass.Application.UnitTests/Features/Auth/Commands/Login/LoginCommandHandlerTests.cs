using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Application.Features.Auth.Commands.Login;
using TuteClass.Domain.Entities.Users;
using Xunit;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.Login;

public sealed class LoginCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IPasswordHasher> _passwordHasherMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IDateTime> _dateTimeMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<ILogger<LoginCommandHandler>> _loggerMock = new();

    private readonly LoginCommandHandler _sut;

    public LoginCommandHandlerTests()
    {
        _tokenServiceMock.Setup(x => x.RefreshTokenExpirationDays).Returns(7);

        _sut = new LoginCommandHandler(
            _userRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _passwordHasherMock.Object,
            _tokenServiceMock.Object,
            _dateTimeMock.Object,
            _currentUserMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_VerifiedUserWithValidCredentials_ShouldReturnAuthResponseAndUpdateLastLoginAt()
    {
        // Arrange
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);

        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "student@tuteclass.com",
            PasswordHash = "hashed_pass",
            Status = "Active",
            EmailVerified = true,
            FullName = "Student User",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        _userRepositoryMock.Setup(x => x.GetByEmailWithRoleAsync("student@tuteclass.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _passwordHasherMock.Setup(x => x.Verify("Password123!", "hashed_pass"))
            .Returns(true);

        _tokenServiceMock.Setup(x => x.GenerateAccessToken(user, "Student"))
            .Returns(new AccessTokenResult("access_token_123", utcNow.AddMinutes(15)));

        _tokenServiceMock.Setup(x => x.GenerateRefreshToken())
            .Returns("raw_refresh_token");

        _tokenServiceMock.Setup(x => x.HashRefreshToken("raw_refresh_token"))
            .Returns("hashed_refresh_token");

        var command = new LoginCommand("student@tuteclass.com", "Password123!");

        // Act
        var result = await _sut.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.AccessToken.Should().Be("access_token_123");
        result.RefreshToken.Should().Be("raw_refresh_token");
        result.AccessTokenExpiresAt.Should().Be(utcNow.AddMinutes(15));
        result.RefreshTokenExpiresAt.Should().Be(utcNow.AddDays(7));
        result.User.UserId.Should().Be(user.UserId);
        result.User.RoleName.Should().Be("Student");

        user.LastLoginAt.Should().Be(utcNow);

        _userRepositoryMock.Verify(x => x.AddRefreshTokenAsync(
            It.Is<RefreshTokenEntity>(t => t.UserId == user.UserId && t.TokenHash == "hashed_refresh_token"),
            It.IsAny<CancellationToken>()), Times.Once);

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_UserNotFound_ShouldThrowUnauthorizedException()
    {
        // Arrange
        _userRepositoryMock.Setup(x => x.GetByEmailWithRoleAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var command = new LoginCommand("unknown@tuteclass.com", "Password123!");

        // Act
        var act = async () => await _sut.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*Invalid email or password*");
    }

    [Fact]
    public async Task Handle_WrongPassword_ShouldThrowUnauthorizedException()
    {
        // Arrange
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "student@tuteclass.com",
            PasswordHash = "hashed_pass",
            Status = "Active"
        };

        _userRepositoryMock.Setup(x => x.GetByEmailWithRoleAsync("student@tuteclass.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _passwordHasherMock.Setup(x => x.Verify("WrongPass", "hashed_pass"))
            .Returns(false);

        var command = new LoginCommand("student@tuteclass.com", "WrongPass");

        // Act
        var act = async () => await _sut.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*Invalid email or password*");
    }

    [Fact]
    public async Task Handle_InactiveAccount_ShouldThrowUnauthorizedException()
    {
        // Arrange
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "banned@tuteclass.com",
            PasswordHash = "hashed_pass",
            Status = "Banned"
        };

        _userRepositoryMock.Setup(x => x.GetByEmailWithRoleAsync("banned@tuteclass.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _passwordHasherMock.Setup(x => x.Verify("Password123!", "hashed_pass"))
            .Returns(true);

        var command = new LoginCommand("banned@tuteclass.com", "Password123!");

        // Act
        var act = async () => await _sut.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*inactive or banned*");
    }

    [Fact]
    public async Task Handle_NullPasswordHash_ShouldReturnGenericUnauthorizedResponse()
    {
        var user = new User
        {
            Email = "oauth@tuteclass.com",
            PasswordHash = null,
            Status = "Active"
        };
        _userRepositoryMock.Setup(x => x.GetByEmailWithRoleAsync(
                "oauth@tuteclass.com",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var act = async () => await _sut.Handle(
            new LoginCommand("oauth@tuteclass.com", "Password123!"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("Invalid email or password.");
        _passwordHasherMock.Verify(
            x => x.Verify(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_UnverifiedUserWithValidCredentials_ShouldThrowUnauthorizedException()
    {
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "unverified@tuteclass.com",
            PasswordHash = "hash",
            Status = "Active",
            EmailVerified = false,
            FullName = "Unverified User",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };
        _userRepositoryMock.Setup(x => x.GetByEmailWithRoleAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _passwordHasherMock.Setup(x => x.Verify("Password123!", "hash")).Returns(true);
        var act = async () => await _sut.Handle(
            new LoginCommand(user.Email, "Password123!"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("Email verification is required before login.");
        _tokenServiceMock.Verify(
            x => x.GenerateAccessToken(It.IsAny<User>(), It.IsAny<string>()),
            Times.Never);
        _userRepositoryMock.Verify(
            x => x.AddRefreshTokenAsync(It.IsAny<RefreshTokenEntity>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_SaveChangesFailure_ShouldPropagateAndNotReturnAuthResponse()
    {
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "failure@tuteclass.com",
            PasswordHash = "hash",
            Status = "Active",
            EmailVerified = true,
            FullName = "Failure User",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };
        _userRepositoryMock.Setup(x => x.GetByEmailWithRoleAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _passwordHasherMock.Setup(x => x.Verify("Password123!", "hash")).Returns(true);
        _tokenServiceMock.Setup(x => x.GenerateAccessToken(user, "Student"))
            .Returns(new AccessTokenResult("access", utcNow.AddMinutes(15)));
        _tokenServiceMock.Setup(x => x.GenerateRefreshToken()).Returns("refresh");
        _tokenServiceMock.Setup(x => x.HashRefreshToken("refresh")).Returns("refresh_hash");
        _unitOfWorkMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Database unavailable"));

        var act = async () => await _sut.Handle(
            new LoginCommand(user.Email, "Password123!"),
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Database unavailable");
    }
}
