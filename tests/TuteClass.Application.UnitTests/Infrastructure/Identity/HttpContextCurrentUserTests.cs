using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Domain.Entities.Users;
using TuteClass.Infrastructure.Identity;
using Xunit;

namespace TuteClass.Application.UnitTests.Infrastructure.Identity;

public sealed class HttpContextCurrentUserTests
{
    [Fact]
    public void Properties_WhenUserIsAuthenticated_ShouldReturnUserIdAndEmailAndIsAuthenticatedTrue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var email = "student@tuteclass.com";

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, email)
        };

        var identity = new ClaimsIdentity(claims, "TestAuth");
        var claimsPrincipal = new ClaimsPrincipal(identity);

        var httpContext = new DefaultHttpContext
        {
            User = claimsPrincipal
        };

        var mockAccessor = new Mock<IHttpContextAccessor>();
        mockAccessor.Setup(x => x.HttpContext).Returns(httpContext);

        var sut = new HttpContextCurrentUser(mockAccessor.Object);

        // Act & Assert
        sut.IsAuthenticated.Should().BeTrue();
        sut.UserId.Should().Be(userId);
        sut.Email.Should().Be(email);
    }

    [Fact]
    public void Properties_WhenUserIsAuthenticatedViaValidatedJwtToken_ShouldBeReadByHttpContextCurrentUser()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var email = "teacher@tuteclass.com";
        var user = new User { UserId = userId, Email = email, FullName = "Test Teacher" };

        var jwtOptions = new JwtOptions
        {
            Issuer = "TuteClass.API.Test",
            Audience = "TuteClass.Client.Test",
            SecretKey = "TestSecretKeyThatIsAtLeast32BytesLongForSecurity!",
            AccessTokenExpirationMinutes = 15
        };

        var mockDateTime = new Mock<IDateTime>();
        mockDateTime.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        var tokenService = new JwtTokenService(Options.Create(jwtOptions), mockDateTime.Object);
        var tokenResult = tokenService.GenerateAccessToken(user, "Teacher");

        var handler = new JwtSecurityTokenHandler();
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey)),
            ClockSkew = TimeSpan.FromSeconds(5)
        };

        var validatedPrincipal = handler.ValidateToken(tokenResult.Token, validationParameters, out _);

        var httpContext = new DefaultHttpContext { User = validatedPrincipal };
        var mockAccessor = new Mock<IHttpContextAccessor>();
        mockAccessor.Setup(x => x.HttpContext).Returns(httpContext);

        var sut = new HttpContextCurrentUser(mockAccessor.Object);

        // Act & Assert
        sut.IsAuthenticated.Should().BeTrue();
        sut.UserId.Should().Be(userId);
        sut.Email.Should().Be(email);
    }

    [Fact]
    public void Properties_WhenRequestIsAnonymous_ShouldReturnNullAndIsAuthenticatedFalse()
    {
        // Arrange
        var httpContext = new DefaultHttpContext(); // No User set

        var mockAccessor = new Mock<IHttpContextAccessor>();
        mockAccessor.Setup(x => x.HttpContext).Returns(httpContext);

        var sut = new HttpContextCurrentUser(mockAccessor.Object);

        // Act & Assert
        sut.IsAuthenticated.Should().BeFalse();
        sut.UserId.Should().BeNull();
        sut.Email.Should().BeNull();
    }

    [Fact]
    public void Properties_WhenUserIdClaimIsMalformed_ShouldNotThrowExceptionAndReturnNullUserId()
    {
        // Arrange
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "invalid-guid-string"),
            new Claim(ClaimTypes.Email, "student@tuteclass.com")
        };

        var identity = new ClaimsIdentity(claims, "TestAuth");
        var claimsPrincipal = new ClaimsPrincipal(identity);

        var httpContext = new DefaultHttpContext
        {
            User = claimsPrincipal
        };

        var mockAccessor = new Mock<IHttpContextAccessor>();
        mockAccessor.Setup(x => x.HttpContext).Returns(httpContext);

        var sut = new HttpContextCurrentUser(mockAccessor.Object);

        // Act & Assert
        sut.UserId.Should().BeNull();
        sut.IsAuthenticated.Should().BeFalse();
        sut.Email.Should().Be("student@tuteclass.com");
    }

    [Fact]
    public void IpAddress_WithUntrustedForwardedHeader_ShouldUseRemoteIpAddress()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("127.0.0.1");
        httpContext.Request.Headers["X-Forwarded-For"] = "203.0.113.99";
        var mockAccessor = new Mock<IHttpContextAccessor>();
        mockAccessor.Setup(x => x.HttpContext).Returns(httpContext);

        var sut = new HttpContextCurrentUser(mockAccessor.Object);

        sut.IpAddress.Should().Be("127.0.0.1");
    }
}
