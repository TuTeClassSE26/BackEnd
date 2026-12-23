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

        var tokens = new Mock<IUserTokenRepository>();
        tokens.Setup(x => x.GetActiveTokensAsync(
                It.IsAny<Guid>(),
                UserTokenTypes.EmailVerification,
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var tokenGenerator = new Mock<ISecureTokenGenerator>();
        tokenGenerator.Setup(x => x.GenerateToken(It.IsAny<int>())).Returns("verify-token");

        var tokenHasher = new Mock<ITokenHasher>();
        tokenHasher.Setup(x => x.Hash("verify-token")).Returns("verify-token-hash");

        var linkBuilder = new Mock<IAuthLinkBuilder>();
        linkBuilder.Setup(x => x.BuildEmailVerificationLink("verify-token"))
            .Returns("https://app.test/verify-email?token=verify-token");

        var emails = new Mock<IEmailSender>();

        var sut = CreateSut(
            users.Object,
            userTokens: tokens.Object,
            uow: uow.Object,
            passwordHasher: hasher.Object,
            tokenHasher: tokenHasher.Object,
            tokenGenerator: tokenGenerator.Object,
            emailSender: emails.Object,
            authLinkBuilder: linkBuilder.Object);

        var result = await sut.RegisterAsync(new RegisterInput("Student A", "s@test.com", "password1", null));

        result.Email.Should().Be("s@test.com");
        result.RoleName.Should().Be("Student");
        result.EmailVerified.Should().BeFalse();
        result.ResendAvailableAt.Should().BeAfter(DateTime.UtcNow);
        users.Verify(x => x.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Once);
        tokens.Verify(x => x.AddAsync(
            It.Is<UserToken>(token =>
                token.UserId == result.UserId &&
                token.TokenType == UserTokenTypes.EmailVerification &&
                token.TokenHash == "verify-token-hash"),
            It.IsAny<CancellationToken>()), Times.Once);
        emails.Verify(x => x.SendAsync(
            It.Is<EmailMessage>(message =>
                message.To.Any(recipient => recipient.Email == "s@test.com") &&
                message.Subject == "Verify your TuteClass email"),
            It.IsAny<CancellationToken>()), Times.Once);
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

        var result = await sut.ForgotPasswordAsync(new ForgotPasswordInput("missing@test.com"));

        result.OtpExpiresInMinutes.Should().Be(5);
        result.OtpExpiresAt.Should().BeAfter(DateTime.UtcNow);
        result.ResendAvailableAt.Should().BeAfter(DateTime.UtcNow);
        emails.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ForgotPassword_LocalUser_SendsSixDigitOtp()
    {
        var user = new User
        {
            UserId = Guid.NewGuid(),
            Email = "a@test.com",
            FullName = "User A",
            Provider = "Local",
            PasswordHash = "hash"
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync("a@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var tokens = new Mock<IUserTokenRepository>();
        tokens.Setup(x => x.GetActiveTokensAsync(
                It.IsAny<Guid>(),
                UserTokenTypes.PasswordReset,
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var tokenGenerator = new Mock<ISecureTokenGenerator>();
        tokenGenerator.Setup(x => x.GenerateNumericCode(It.IsAny<int>())).Returns("123456");

        var tokenHasher = new Mock<ITokenHasher>();
        tokenHasher.Setup(x => x.Hash("123456")).Returns("otp-hash");

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var emails = new Mock<IEmailSender>();

        var sut = CreateSut(
            users.Object,
            userTokens: tokens.Object,
            uow: uow.Object,
            tokenHasher: tokenHasher.Object,
            tokenGenerator: tokenGenerator.Object,
            emailSender: emails.Object);

        var result = await sut.ForgotPasswordAsync(new ForgotPasswordInput("a@test.com"));

        result.OtpExpiresInMinutes.Should().Be(5);
        result.OtpExpiresAt.Should().BeAfter(DateTime.UtcNow);
        result.ResendAvailableAt.Should().BeAfter(DateTime.UtcNow);
        tokens.Verify(x => x.AddAsync(
            It.Is<UserToken>(token =>
                token.UserId == user.UserId &&
                token.TokenType == UserTokenTypes.PasswordReset &&
                token.TokenHash == "otp-hash"),
            It.IsAny<CancellationToken>()), Times.Once);
        emails.Verify(x => x.SendAsync(
            It.Is<EmailMessage>(message =>
                message.To.Any(recipient => recipient.Email == "a@test.com") &&
                message.HtmlBody.Contains("123456") &&
                message.TextBody != null &&
                message.TextBody.Contains("123456")),
            It.IsAny<CancellationToken>()), Times.Once);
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

    [Fact]
    public async Task GoogleLogin_NewTeacher_CreatesTeacherProfile()
    {
        var role = new Role { RoleId = 2, RoleName = "Teacher" };
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByGoogleIdAsync("google-id", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        users.Setup(x => x.GetByEmailAsync("teacher@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        users.Setup(x => x.GetRoleByNameAsync("Teacher", It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);

        var googleOAuth = new Mock<IGoogleOAuthService>();
        googleOAuth.Setup(x => x.VerifyIdTokenAsync("id-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleUserInfo("google-id", "teacher@test.com", true, "Teacher A", null));

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), "Teacher"))
            .Returns(new AccessTokenResult("access-token", DateTime.UtcNow.AddMinutes(15)));
        tokenService.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");
        tokenService.Setup(x => x.HashRefreshToken("refresh-token")).Returns("refresh-token-hash");
        tokenService.Setup(x => x.RefreshTokenExpirationDays).Returns(7);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var sut = CreateSut(users.Object, uow: uow.Object, tokenService: tokenService.Object, googleOAuth: googleOAuth.Object);

        var result = await sut.GoogleLoginAsync(new GoogleLoginInput("id-token", "Teacher"));

        result.User.RoleName.Should().Be("Teacher");
        result.User.IsFirstLogin.Should().BeTrue();
        users.Verify(x => x.AddAsync(
            It.Is<User>(user =>
                user.RoleId == role.RoleId &&
                user.TeacherProfile != null &&
                user.StudentProfile == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_FirstSuccessfulLogin_ReturnsIsFirstLoginTrue()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailWithRoleAsync("a@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Email = "a@test.com",
                FullName = "User A",
                PasswordHash = "hash",
                Status = "Active",
                EmailVerified = true,
                LastLoginAt = null,
                Role = new Role { RoleName = "Student" }
            });
        users.Setup(x => x.TryMarkFirstLoginAsync(userId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Verify("password1", "hash")).Returns(true);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), "Student"))
            .Returns(new AccessTokenResult("access-token", DateTime.UtcNow.AddMinutes(15)));
        tokenService.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");
        tokenService.Setup(x => x.HashRefreshToken("refresh-token")).Returns("refresh-hash");
        tokenService.Setup(x => x.RefreshTokenExpirationDays).Returns(7);

        var sut = CreateSut(
            users.Object,
            uow: Mock.Of<IUnitOfWork>(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()) == Task.FromResult(1)),
            passwordHasher: hasher.Object,
            tokenService: tokenService.Object);

        var result = await sut.LoginAsync(new LoginInput("a@test.com", "password1"));

        result.User.IsFirstLogin.Should().BeTrue();
        users.Verify(
            x => x.TryMarkFirstLoginAsync(userId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Once);
        users.Verify(
            x => x.SetLastLoginAtAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Login_SubsequentLogin_ReturnsIsFirstLoginFalse()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailWithRoleAsync("a@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Email = "a@test.com",
                FullName = "User A",
                PasswordHash = "hash",
                Status = "Active",
                EmailVerified = true,
                LastLoginAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc),
                Role = new Role { RoleName = "Teacher" }
            });
        users.Setup(x => x.TryMarkFirstLoginAsync(userId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Verify("password1", "hash")).Returns(true);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), "Teacher"))
            .Returns(new AccessTokenResult("access-token", DateTime.UtcNow.AddMinutes(15)));
        tokenService.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");
        tokenService.Setup(x => x.HashRefreshToken("refresh-token")).Returns("refresh-hash");
        tokenService.Setup(x => x.RefreshTokenExpirationDays).Returns(7);

        var sut = CreateSut(
            users.Object,
            uow: Mock.Of<IUnitOfWork>(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()) == Task.FromResult(1)),
            passwordHasher: hasher.Object,
            tokenService: tokenService.Object);

        var result = await sut.LoginAsync(new LoginInput("a@test.com", "password1"));

        result.User.IsFirstLogin.Should().BeFalse();
        users.Verify(
            x => x.SetLastLoginAtAsync(userId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GoogleLogin_ExistingUser_ReturnsIsFirstLoginFalseWhenAlreadyLoggedIn()
    {
        var userId = Guid.NewGuid();
        var role = new Role { RoleId = 3, RoleName = "Student" };
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByGoogleIdAsync("google-id", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Email = "s@test.com",
                FullName = "Student A",
                GoogleId = "google-id",
                Status = "Active",
                RoleId = role.RoleId,
                LastLoginAt = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        users.Setup(x => x.GetRoleByIdAsync(role.RoleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(role);
        users.Setup(x => x.TryMarkFirstLoginAsync(userId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var googleOAuth = new Mock<IGoogleOAuthService>();
        googleOAuth.Setup(x => x.VerifyIdTokenAsync("id-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GoogleUserInfo("google-id", "s@test.com", true, "Student A", null));

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), "Student"))
            .Returns(new AccessTokenResult("access-token", DateTime.UtcNow.AddMinutes(15)));
        tokenService.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");
        tokenService.Setup(x => x.HashRefreshToken("refresh-token")).Returns("refresh-hash");
        tokenService.Setup(x => x.RefreshTokenExpirationDays).Returns(7);

        var sut = CreateSut(
            users.Object,
            uow: Mock.Of<IUnitOfWork>(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()) == Task.FromResult(1)),
            tokenService: tokenService.Object,
            googleOAuth: googleOAuth.Object);

        var result = await sut.GoogleLoginAsync(new GoogleLoginInput("id-token", null));

        result.User.IsFirstLogin.Should().BeFalse();
        users.Verify(
            x => x.SetLastLoginAtAsync(userId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Login_ConcurrentFirstLogin_OnlyOneCallerGetsIsFirstLoginTrue()
    {
        var userId = Guid.NewGuid();
        var claimCount = 0;
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailWithRoleAsync("a@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new User
            {
                UserId = userId,
                Email = "a@test.com",
                FullName = "User A",
                PasswordHash = "hash",
                Status = "Active",
                EmailVerified = true,
                LastLoginAt = null,
                Role = new Role { RoleName = "Student" }
            });
        users.Setup(x => x.TryMarkFirstLoginAsync(userId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Interlocked.Increment(ref claimCount) == 1);

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Verify("password1", "hash")).Returns(true);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), "Student"))
            .Returns(new AccessTokenResult("access-token", DateTime.UtcNow.AddMinutes(15)));
        tokenService.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");
        tokenService.Setup(x => x.HashRefreshToken(It.IsAny<string>())).Returns("refresh-hash");
        tokenService.Setup(x => x.RefreshTokenExpirationDays).Returns(7);

        var uow = Mock.Of<IUnitOfWork>(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()) == Task.FromResult(1));
        var sut1 = CreateSut(users.Object, uow: uow, passwordHasher: hasher.Object, tokenService: tokenService.Object);
        var sut2 = CreateSut(users.Object, uow: uow, passwordHasher: hasher.Object, tokenService: tokenService.Object);

        var results = await Task.WhenAll(
            sut1.LoginAsync(new LoginInput("a@test.com", "password1")),
            sut2.LoginAsync(new LoginInput("a@test.com", "password1")));

        results.Count(r => r.User.IsFirstLogin).Should().Be(1);
        results.Count(r => !r.User.IsFirstLogin).Should().Be(1);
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
