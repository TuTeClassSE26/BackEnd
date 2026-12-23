using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Domain.Entities.Users;
using TuteClass.Infrastructure.Identity;
using Xunit;

namespace TuteClass.Application.UnitTests.Infrastructure.Identity;

public sealed class JwtTokenServiceTests
{
    private readonly JwtOptions _jwtOptions = new()
    {
        Issuer = "TuteClass.API.Test",
        Audience = "TuteClass.Client.Test",
        SecretKey = "TestSecretKeyThatIsAtLeast32BytesLongForSecurity!",
        AccessTokenExpirationMinutes = 15,
        RefreshTokenExpirationDays = 7
    };

    private readonly Mock<IDateTime> _mockDateTime;
    private readonly JwtTokenService _sut;
    private readonly DateTime _fixedUtcNow = new(2026, 8, 9, 12, 0, 0, DateTimeKind.Utc);

    public JwtTokenServiceTests()
    {
        _mockDateTime = new Mock<IDateTime>();
        _mockDateTime.Setup(x => x.UtcNow).Returns(_fixedUtcNow);

        var options = Options.Create(_jwtOptions);
        _sut = new JwtTokenService(options, _mockDateTime.Object);
    }

    [Fact]
    public void GenerateAccessToken_ShouldCreateValidJwtToken_WithRequiredClaimsAndExpiry()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            Email = "teacher@tuteclass.com",
            FullName = "Test Teacher"
        };
        var roleName = "Teacher";

        // Act
        var result = _sut.GenerateAccessToken(user, roleName);

        // Assert
        result.Token.Should().NotBeNullOrWhiteSpace();

        var handler = new JwtSecurityTokenHandler();
        var jwtToken = handler.ReadJwtToken(result.Token);

        jwtToken.Issuer.Should().Be(_jwtOptions.Issuer);

        var claims = jwtToken.Claims.ToList();

        claims.Should().Contain(c => c.Value == userId.ToString());
        claims.Should().Contain(c => c.Value == "teacher@tuteclass.com");
        claims.Should().Contain(c => c.Value == "Teacher");

        jwtToken.ValidTo.Should().Be(result.ExpiresAt);
        result.ExpiresAt.Should().Be(_fixedUtcNow.AddMinutes(15));
    }

    [Fact]
    public void GenerateRefreshToken_ShouldReturnNonEmptyAndUniqueTokens()
    {
        // Act
        var token1 = _sut.GenerateRefreshToken();
        var token2 = _sut.GenerateRefreshToken();

        // Assert
        token1.Should().NotBeNullOrWhiteSpace();
        token2.Should().NotBeNullOrWhiteSpace();
        token1.Should().NotBe(token2);
    }

    [Fact]
    public void HashRefreshToken_ShouldBeDeterministicAndDifferentFromRawToken()
    {
        // Arrange
        var rawToken = _sut.GenerateRefreshToken();
        var rawToken2 = _sut.GenerateRefreshToken();

        // Act
        var hash1 = _sut.HashRefreshToken(rawToken);
        var hash1Again = _sut.HashRefreshToken(rawToken);
        var hash2 = _sut.HashRefreshToken(rawToken2);

        // Assert
        hash1.Should().NotBeNullOrWhiteSpace();
        hash1.Should().NotBe(rawToken);
        hash1.Should().Be(hash1Again);
        hash1.Should().NotBe(hash2);
    }

    [Fact]
    public void GenerateAccessToken_ShouldValidateIssuerAudienceLifetimeAndRole()
    {
        var utcNow = DateTime.UtcNow;
        _mockDateTime.Setup(x => x.UtcNow).Returns(utcNow);
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "teacher@tuteclass.com",
            FullName = "Teacher"
        };
        var result = _sut.GenerateAccessToken(user, "Teacher");
        var handler = new JwtSecurityTokenHandler();
        var validationParameters = CreateValidationParameters();

        var principal = handler.ValidateToken(result.Token, validationParameters, out var validatedToken);

        validatedToken.Should().BeOfType<JwtSecurityToken>();
        principal.IsInRole("Teacher").Should().BeTrue();
        principal.FindFirst(ClaimTypes.NameIdentifier)?.Value.Should().Be(user.UserId.ToString());
        principal.FindFirst(ClaimTypes.Email)?.Value.Should().Be(user.Email);
    }

    [Fact]
    public void GenerateAccessToken_WithWrongAudience_ShouldFailValidation()
    {
        _mockDateTime.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "student@tuteclass.com"
        };
        var result = _sut.GenerateAccessToken(user, "Student");
        var validationParameters = CreateValidationParameters();
        validationParameters.ValidAudience = "Different.Audience";
        var handler = new JwtSecurityTokenHandler();

        var act = () => handler.ValidateToken(result.Token, validationParameters, out _);

        act.Should().Throw<SecurityTokenInvalidAudienceException>();
    }

    private TokenValidationParameters CreateValidationParameters()
        => new()
        {
            ValidateIssuer = true,
            ValidIssuer = _jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = _jwtOptions.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.SecretKey)),
            ClockSkew = TimeSpan.Zero
        };
}
