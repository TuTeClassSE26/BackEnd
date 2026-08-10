using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.Commands.Logout;
using TuteClass.Domain.Entities.Users;
using Xunit;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.Logout;

public sealed class LogoutCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IDateTime> _dateTimeMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<ILogger<LogoutCommandHandler>> _loggerMock = new();

    private readonly LogoutCommandHandler _sut;

    public LogoutCommandHandlerTests()
    {
        _sut = new LogoutCommandHandler(
            _userRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _tokenServiceMock.Object,
            _dateTimeMock.Object,
            _currentUserMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_ActiveToken_ShouldSetRevokedAtAndSaveChanges()
    {
        // Arrange
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);

        var activeToken = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            TokenHash = "active_hash",
            RevokedAt = null
        };

        _tokenServiceMock.Setup(x => x.HashRefreshToken("raw_active_token"))
            .Returns("active_hash");

        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("active_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeToken);

        var command = new LogoutCommand("raw_active_token");

        // Act
        await _sut.Handle(command, CancellationToken.None);

        // Assert
        activeToken.RevokedAt.Should().Be(utcNow);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_UnknownToken_ShouldBeIdempotentAndNotSave()
    {
        // Arrange
        _tokenServiceMock.Setup(x => x.HashRefreshToken("unknown_token"))
            .Returns("unknown_hash");

        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("unknown_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshTokenEntity?)null);

        var command = new LogoutCommand("unknown_token");

        // Act
        var act = async () => await _sut.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().NotThrowAsync();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_AlreadyRevokedToken_ShouldBeIdempotentAndNotSave()
    {
        var revokedAt = new DateTime(2026, 8, 9, 10, 0, 0, DateTimeKind.Utc);
        var token = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            TokenHash = "revoked_hash",
            RevokedAt = revokedAt
        };
        _tokenServiceMock.Setup(x => x.HashRefreshToken("revoked_token")).Returns("revoked_hash");
        _userRepositoryMock.Setup(x => x.GetRefreshTokenByHashAsync("revoked_hash", It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);

        await _sut.Handle(new LogoutCommand("revoked_token"), CancellationToken.None);

        token.RevokedAt.Should().Be(revokedAt);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
