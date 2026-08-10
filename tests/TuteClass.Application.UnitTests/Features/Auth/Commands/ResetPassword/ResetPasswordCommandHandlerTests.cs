using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.Commands.ResetPassword;
using TuteClass.Domain.Entities.Users;
using Xunit;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.ResetPassword;

public sealed class ResetPasswordCommandHandlerTests
{
    private readonly Mock<IPasswordResetTokenService> _tokenServiceMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IPasswordHasher> _passwordHasherMock = new();
    private readonly Mock<IDateTime> _dateTimeMock = new();
    private readonly Mock<ILogger<ResetPasswordCommandHandler>> _loggerMock = new();

    private readonly ResetPasswordCommandHandler _sut;

    public ResetPasswordCommandHandlerTests()
    {
        _sut = new ResetPasswordCommandHandler(
            _tokenServiceMock.Object,
            _userRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _passwordHasherMock.Object,
            _dateTimeMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_ValidToken_ShouldUpdatePasswordHashRevokeActiveTokensAndInvalidateResetToken()
    {
        // Arrange
        var utcNow = new DateTime(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);
        _dateTimeMock.Setup(x => x.UtcNow).Returns(utcNow);

        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "student@tuteclass.com",
            PasswordHash = "old_hash"
        };

        _tokenServiceMock.Setup(x => x.ValidateTokenAndGetEmailAsync("valid_reset_token", It.IsAny<CancellationToken>()))
            .ReturnsAsync("student@tuteclass.com");

        _userRepositoryMock.Setup(x => x.GetByEmailAsync("student@tuteclass.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _passwordHasherMock.Setup(x => x.Hash("NewStrongPass123"))
            .Returns("new_hashed_pass");

        var activeTokens = new List<RefreshTokenEntity>
        {
            new RefreshTokenEntity { RefreshTokenId = Guid.NewGuid(), UserId = user.UserId, RevokedAt = null },
            new RefreshTokenEntity { RefreshTokenId = Guid.NewGuid(), UserId = user.UserId, RevokedAt = null }
        };

        _userRepositoryMock.Setup(x => x.GetActiveRefreshTokensAsync(user.UserId, utcNow, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeTokens);

        var command = new ResetPasswordCommand("valid_reset_token", "NewStrongPass123");

        // Act
        await _sut.Handle(command, CancellationToken.None);

        // Assert
        user.PasswordHash.Should().Be("new_hashed_pass");
        activeTokens.Should().AllSatisfy(t => t.RevokedAt.Should().Be(utcNow));

        _tokenServiceMock.Verify(x => x.InvalidateTokenAsync("valid_reset_token", It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_InvalidToken_ShouldThrowBadRequestException()
    {
        // Arrange
        _tokenServiceMock.Setup(x => x.ValidateTokenAndGetEmailAsync("invalid_token", It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);

        var command = new ResetPasswordCommand("invalid_token", "NewStrongPass123");

        // Act
        var act = async () => await _sut.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Invalid or expired reset token*");
    }

}
