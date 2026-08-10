using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Application.Features.Auth.Commands.RefreshToken;
using TuteClass.Domain.Entities.Users;
using Xunit;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.RefreshToken;

public sealed class RefreshTokenCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IDateTime> _dateTimeMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<ILogger<RefreshTokenCommandHandler>> _loggerMock = new();

    private readonly RefreshTokenCommandHandler _sut;

    public RefreshTokenCommandHandlerTests()
    {
        _tokenServiceMock.Setup(x => x.RefreshTokenExpirationDays).Returns(7);

        _sut = new RefreshTokenCommandHandler(
            _userRepositoryMock.Object,
            _tokenServiceMock.Object,
            _dateTimeMock.Object,
            _currentUserMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_ValidToken_ShouldRotateTokenRevokeOldAndReturnNewPair()
    {
        // Arrange
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);

        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "student@tuteclass.com",
            Status = "Active",
            FullName = "Student User",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var oldTokenEntity = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            UserId = user.UserId,
            TokenHash = "old_token_hash",
            ExpiresAt = utcNow.AddDays(1),
            RevokedAt = null,
            User = user
        };

        _tokenServiceMock.Setup(x => x.HashRefreshToken("raw_old_token"))
            .Returns("old_token_hash");

        _tokenServiceMock.Setup(x => x.HashRefreshToken("raw_new_token"))
            .Returns("new_token_hash");

        _tokenServiceMock.Setup(x => x.GenerateAccessToken(user, "Student"))
            .Returns(new AccessTokenResult("new_access_token", utcNow.AddMinutes(15)));

        _tokenServiceMock.Setup(x => x.GenerateRefreshToken())
            .Returns("raw_new_token");

        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("old_token_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(oldTokenEntity);
        _userRepositoryMock.Setup(x => x.TryRotateRefreshTokenAsync(
                oldTokenEntity.RefreshTokenId,
                utcNow,
                It.IsAny<string?>(),
                "new_token_hash",
                It.IsAny<RefreshTokenEntity>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var command = new RefreshTokenCommand("raw_old_token");

        // Act
        var result = await _sut.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.AccessToken.Should().Be("new_access_token");
        result.RefreshToken.Should().Be("raw_new_token");

        _userRepositoryMock.Verify(x => x.TryRotateRefreshTokenAsync(
            oldTokenEntity.RefreshTokenId,
            utcNow,
            It.IsAny<string?>(),
            "new_token_hash",
            It.Is<RefreshTokenEntity>(t => t.UserId == user.UserId && t.TokenHash == "new_token_hash"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_RevokedToken_ShouldThrowUnauthorizedException()
    {
        // Arrange
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);

        var revokedTokenEntity = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            TokenHash = "revoked_hash",
            ExpiresAt = utcNow.AddDays(1),
            RevokedAt = utcNow.AddHours(-1)
        };

        _tokenServiceMock.Setup(x => x.HashRefreshToken("raw_revoked_token"))
            .Returns("revoked_hash");

        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("revoked_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(revokedTokenEntity);

        var command = new RefreshTokenCommand("raw_revoked_token");

        // Act
        var act = async () => await _sut.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*revoked*");
    }

    [Fact]
    public async Task Handle_ExpiredToken_ShouldThrowUnauthorizedException()
    {
        // Arrange
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);

        var expiredTokenEntity = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            TokenHash = "expired_hash",
            ExpiresAt = utcNow.AddMinutes(-5),
            RevokedAt = null
        };

        _tokenServiceMock.Setup(x => x.HashRefreshToken("raw_expired_token"))
            .Returns("expired_hash");

        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("expired_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredTokenEntity);

        var command = new RefreshTokenCommand("raw_expired_token");

        // Act
        var act = async () => await _sut.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*expired*");
    }

    [Fact]
    public async Task Handle_UnknownToken_ShouldThrowUnauthorizedException()
    {
        _tokenServiceMock.Setup(x => x.HashRefreshToken("unknown_token")).Returns("unknown_hash");
        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("unknown_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshTokenEntity?)null);

        var act = async () => await _sut.Handle(
            new RefreshTokenCommand("unknown_token"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*Invalid refresh token*");
    }

    [Fact]
    public async Task Handle_InactiveUser_ShouldThrowUnauthorizedException()
    {
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);
        var token = new RefreshTokenEntity
        {
            TokenHash = "inactive_hash",
            ExpiresAt = utcNow.AddDays(1),
            User = new User { Status = "Banned" }
        };
        _tokenServiceMock.Setup(x => x.HashRefreshToken("inactive_token")).Returns("inactive_hash");
        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("inactive_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);

        var act = async () => await _sut.Handle(
            new RefreshTokenCommand("inactive_token"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*inactive or disabled*");
    }

    [Fact]
    public async Task Handle_AtomicRotationLosesRace_ShouldThrowUnauthorizedException()
    {
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "student@test.com",
            FullName = "Student",
            Status = "Active",
            Role = new Role { RoleName = "Student" }
        };
        var token = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            TokenHash = "old_hash",
            ExpiresAt = utcNow.AddDays(1),
            User = user
        };
        _tokenServiceMock.Setup(x => x.HashRefreshToken("old_raw")).Returns("old_hash");
        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("old_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);
        _tokenServiceMock.Setup(x => x.GenerateAccessToken(user, "Student"))
            .Returns(new AccessTokenResult("access", utcNow.AddMinutes(15)));
        _tokenServiceMock.Setup(x => x.GenerateRefreshToken()).Returns("new_raw");
        _tokenServiceMock.Setup(x => x.HashRefreshToken("new_raw")).Returns("new_hash");
        _userRepositoryMock.Setup(x => x.TryRotateRefreshTokenAsync(
                token.RefreshTokenId,
                utcNow,
                It.IsAny<string?>(),
                "new_hash",
                It.IsAny<RefreshTokenEntity>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var act = async () => await _sut.Handle(
            new RefreshTokenCommand("old_raw"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*already been rotated*");
    }

    [Fact]
    public async Task Handle_ReuseAfterSuccessfulRotation_ShouldRejectSecondUse()
    {
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "student@test.com",
            FullName = "Student",
            Status = "Active",
            Role = new Role { RoleName = "Student" }
        };
        var token = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            TokenHash = "old_hash",
            ExpiresAt = utcNow.AddDays(1),
            User = user
        };
        _tokenServiceMock.Setup(x => x.HashRefreshToken("old_raw")).Returns("old_hash");
        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("old_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);
        _tokenServiceMock.Setup(x => x.GenerateAccessToken(user, "Student"))
            .Returns(new AccessTokenResult("access", utcNow.AddMinutes(15)));
        _tokenServiceMock.Setup(x => x.GenerateRefreshToken()).Returns("new_raw");
        _tokenServiceMock.Setup(x => x.HashRefreshToken("new_raw")).Returns("new_hash");
        _userRepositoryMock.Setup(x => x.TryRotateRefreshTokenAsync(
                token.RefreshTokenId,
                utcNow,
                It.IsAny<string?>(),
                "new_hash",
                It.IsAny<RefreshTokenEntity>(),
                It.IsAny<CancellationToken>()))
            .Callback(() => token.RevokedAt = utcNow)
            .ReturnsAsync(true);

        await _sut.Handle(new RefreshTokenCommand("old_raw"), CancellationToken.None);
        var secondUse = async () => await _sut.Handle(
            new RefreshTokenCommand("old_raw"),
            CancellationToken.None);

        await secondUse.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("*revoked*");
        _userRepositoryMock.Verify(x => x.TryRotateRefreshTokenAsync(
            It.IsAny<Guid>(),
            It.IsAny<DateTime>(),
            It.IsAny<string?>(),
            It.IsAny<string>(),
            It.IsAny<RefreshTokenEntity>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
