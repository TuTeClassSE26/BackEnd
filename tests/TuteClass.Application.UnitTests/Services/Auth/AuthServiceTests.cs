using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Application.Services.Auth;
using TuteClass.Application.Services.Auth.Models;
using TuteClass.Application.Services.Auth.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Services.Auth;

public sealed class AuthServiceTests
{
    [Fact]
    public async Task Register_ExistingEmail_ThrowsConflict()
    {
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync("a@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Email = "a@test.com" });

        var sut = CreateSut(users.Object);

        var act = () => sut.RegisterAsync(new RegisterInput("A", "a@test.com", "password1", null));

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Register_Student_Succeeds()
    {
        var role = new Role { RoleId = 3, RoleName = "Student" };
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        users.Setup(x => x.GetRoleByNameAsync("Student", It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Hash("password1")).Returns("hash");

        var sut = CreateSut(users.Object, uow: uow.Object, passwordHasher: hasher.Object);

        var result = await sut.RegisterAsync(new RegisterInput("Student A", "s@test.com", "password1", null));

        result.Email.Should().Be("s@test.com");
        result.RoleName.Should().Be("Student");
        users.Verify(x => x.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_WrongPassword_ThrowsUnauthorized()
    {
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailWithRoleAsync("a@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                Email = "a@test.com",
                PasswordHash = "hash",
                Status = "Active",
                EmailVerified = true,
                Role = new Role { RoleName = "Student" }
            });

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var sut = CreateSut(users.Object, passwordHasher: hasher.Object);

        var act = () => sut.LoginAsync(new LoginInput("a@test.com", "wrong"));

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task ForgotPassword_MissingUser_DoesNotThrow()
    {
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var emails = new Mock<IEmailSender>();
        var sut = CreateSut(users.Object, emailSender: emails.Object);

        await sut.ForgotPasswordAsync(new ForgotPasswordInput("missing@test.com"));

        emails.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task VerifyEmail_InvalidToken_ThrowsBadRequest()
    {
        var tokens = new Mock<IUserTokenRepository>();
        tokens.Setup(x => x.GetActiveByHashAsync(
                It.IsAny<string>(),
                UserTokenTypes.EmailVerification,
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserToken?)null);

        var hasher = new Mock<ITokenHasher>();
        hasher.Setup(x => x.Hash(It.IsAny<string>())).Returns("hash");

        var sut = CreateSut(Mock.Of<IUserRepository>(), userTokens: tokens.Object, tokenHasher: hasher.Object);

        var act = () => sut.VerifyEmailAsync(new VerifyEmailInput("bad-token"));

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Logout_UnknownToken_DoesNotThrow()
    {
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetRefreshTokenByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.HashRefreshToken(It.IsAny<string>())).Returns("hash");

        var sut = CreateSut(users.Object, tokenService: tokenService.Object);

        await sut.LogoutAsync(new LogoutInput("unknown"));
    }

    [Fact]
    public async Task Register_InvalidEmail_ThrowsValidation()
    {
        var sut = CreateSut(Mock.Of<IUserRepository>());

        var act = () => sut.RegisterAsync(new RegisterInput("A", "not-an-email", "password1", null));

        await act.Should().ThrowAsync<ValidationException>();
    }

    private static AuthService CreateSut(
        IUserRepository users,
        IUserTokenRepository? userTokens = null,
        IUnitOfWork? uow = null,
        IPasswordHasher? passwordHasher = null,
        ITokenService? tokenService = null,
        ITokenHasher? tokenHasher = null,
        ISecureTokenGenerator? tokenGenerator = null,
        IDateTime? dateTime = null,
        IEmailSender? emailSender = null,
        IAuthLinkBuilder? authLinkBuilder = null,
        IGoogleOAuthService? googleOAuth = null) =>
        new(
            users,
            userTokens ?? Mock.Of<IUserTokenRepository>(),
            uow ?? Mock.Of<IUnitOfWork>(),
            passwordHasher ?? Mock.Of<IPasswordHasher>(),
            tokenService ?? Mock.Of<ITokenService>(),
            tokenHasher ?? Mock.Of<ITokenHasher>(),
            tokenGenerator ?? Mock.Of<ISecureTokenGenerator>(),
            dateTime ?? CreateDateTime(),
            MockCurrentUser.CreateAnonymous().Object,
            emailSender ?? Mock.Of<IEmailSender>(),
            authLinkBuilder ?? Mock.Of<IAuthLinkBuilder>(),
            googleOAuth ?? Mock.Of<IGoogleOAuthService>(),
            new RegisterValidator(),
            new LoginValidator(),
            new RefreshTokenValidator(),
            new LogoutValidator(),
            new RequestEmailVerificationValidator(),
            new VerifyEmailValidator(),
            new ForgotPasswordValidator(),
            new ResetPasswordValidator(),
            new GoogleLoginValidator(),
            NullLogger<AuthService>.Instance);

    private static IDateTime CreateDateTime()
    {
        var mock = new Mock<IDateTime>();
        mock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);
        return mock.Object;
    }
}
