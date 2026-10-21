using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Users;
using TuteClass.Application.Services.Users.Models;
using TuteClass.Application.Services.Users.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Services.Users;

public sealed class UserProfileServiceTests
{
    [Fact]
    public async Task GetMyProfile_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(Mock.Of<IUserRepository>(), MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.GetMyProfileAsync();

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task GetMyProfile_UserNotFound_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetMyProfileAsync();

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetMyProfile_Teacher_ReturnsBankFields()
    {
        var userId = Guid.NewGuid();
        var user = CreateTeacher(userId);
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetMyProfileAsync();

        result.FullName.Should().Be("GV A");
        result.TeacherBank!.BankName.Should().Be("970436");
        result.StudentProfile.Should().BeNull();
        result.TeachingWindow.Should().NotBeNull();
        result.TeachingWindow!.Start.Should().Be("07:00");
        result.TeachingWindow.End.Should().Be("21:00");
    }

    [Fact]
    public async Task GetMyProfile_Student_ReturnsSchoolAndParent()
    {
        var userId = Guid.NewGuid();
        var user = CreateStudent(userId);
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetMyProfileAsync();

        result.StudentProfile!.SchoolName.Should().Be("THPT A");
        result.TeacherBank.Should().BeNull();
        result.TeachingWindow.Should().BeNull();
    }

    [Fact]
    public async Task UpdateMyProfile_Teacher_UpdatesNameAndPhoneOnly()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "Old",
            Email = "gv@test.com",
            Role = new Role { RoleId = 2, RoleName = "Teacher" },
            RoleId = 2,
            Provider = "local",
            TeacherProfile = new TeacherProfile
            {
                UserId = userId,
                BankAccountNumber = "123",
                BankName = "VCB",
                BankAccountHolderName = "Old"
            }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object, uow.Object);

        var result = await sut.UpdateMyProfileAsync(
            new UpdateMyProfileInput("New Name", "0901", null, null, null, null));

        result.FullName.Should().Be("New Name");
        result.Phone.Should().Be("0901");
        result.TeacherBank!.BankName.Should().Be("970436");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateTeacherBank_Teacher_UpdatesBankFields()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "GV A",
            Email = "gv@test.com",
            Role = new Role { RoleId = 2, RoleName = "Teacher" },
            RoleId = 2,
            Provider = "local",
            TeacherProfile = new TeacherProfile { UserId = userId }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object, uow.Object);

        var result = await sut.UpdateTeacherBankAsync(
            new UpdateTeacherBankInput("999999", "970416", "NEW NAME"));

        result.TeacherBank!.BankName.Should().Be("970416");
        result.TeacherBank.BankAccountNumber.Should().Be("999999");
        result.TeacherBank.BankAccountHolderName.Should().Be("NEW NAME");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateTeacherTeachingWindow_Teacher_UpdatesWindow()
    {
        var userId = Guid.NewGuid();
        var user = CreateTeacher(userId);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object, uow.Object);

        var result = await sut.UpdateTeacherTeachingWindowAsync(
            new UpdateTeacherTeachingWindowInput("08:00", "20:00"));

        result.TeachingWindow!.Start.Should().Be("08:00");
        result.TeachingWindow.End.Should().Be("20:00");
        user.TeacherProfile!.TeachingWindowStart.Should().Be(new TimeOnly(8, 0));
        user.TeacherProfile.TeachingWindowEnd.Should().Be(new TimeOnly(20, 0));
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateTeacherTeachingWindow_Student_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var user = CreateStudent(userId);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.UpdateTeacherTeachingWindowAsync(
            new UpdateTeacherTeachingWindowInput("08:00", "20:00"));

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Only teachers can update the teaching window.");
    }

    [Fact]
    public async Task UpdateTeacherBank_Student_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var user = CreateStudent(userId);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.UpdateTeacherBankAsync(new UpdateTeacherBankInput("123456", "970436", "A"));

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*Only teachers*");
    }

    [Fact]
    public async Task UpdateMyProfile_EmptyFullName_ThrowsValidation()
    {
        var sut = CreateSut(Mock.Of<IUserRepository>(), MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object);

        var act = () => sut.UpdateMyProfileAsync(
            new UpdateMyProfileInput("", null, null, null, null, null));

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task ChangeAvatar_UploadsAndDeletesOld()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "A",
            Email = "a@test.com",
            AvatarUrl = "stub://old.png",
            Provider = "local",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var storage = new Mock<IFileStorage>();
        storage.Setup(x => x.UploadAsync(It.IsAny<Stream>(), "new.png", "image/png", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("stub://new.png");

        var sut = CreateSut(
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            uow.Object,
            fileStorage: storage.Object);

        await using var stream = new MemoryStream([1, 2, 3]);
        var result = await sut.ChangeAvatarAsync(new ChangeAvatarInput(stream, "new.png", "image/png"));

        result.AvatarUrl.Should().Be("stub://new.png");
        storage.Verify(x => x.DeleteAsync("stub://old.png", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ChangePassword_Valid_RevokesOtherTokens_KeepsCurrent()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "A",
            Email = "a@test.com",
            PasswordHash = "old-hash",
            Provider = "local",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var now = new DateTime(2026, 8, 8, 12, 0, 0, DateTimeKind.Utc);
        var currentToken = new RefreshToken { UserId = userId, TokenHash = "hash-current", ExpiresAt = now.AddDays(7) };
        var otherToken = new RefreshToken { UserId = userId, TokenHash = "hash-other", ExpiresAt = now.AddDays(7) };
        var tokens = new List<RefreshToken> { currentToken, otherToken };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        users.Setup(x => x.GetActiveRefreshTokensAsync(userId, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(x => x.Verify("OldPassword1!", "old-hash")).Returns(true);
        hasher.Setup(x => x.Hash("NewPassword1!")).Returns("new-hash");

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.HashRefreshToken("raw-current")).Returns("hash-current");

        var sut = CreateSut(
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            uow.Object,
            passwordHasher: hasher.Object,
            dateTime: dateTime.Object,
            tokenService: tokenService.Object);

        await sut.ChangePasswordAsync(new ChangePasswordInput("OldPassword1!", "NewPassword1!", "raw-current"));

        user.PasswordHash.Should().Be("new-hash");
        currentToken.RevokedAt.Should().BeNull();
        otherToken.RevokedAt.Should().Be(now);
    }

    [Fact]
    public async Task ChangePassword_NullHash_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "G",
            Email = "g@test.com",
            PasswordHash = null,
            Provider = "google",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var sut = CreateSut(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.ChangePasswordAsync(
            new ChangePasswordInput("OldPassword1!", "NewPassword1!", "raw-current"));

        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*no local password*");
    }

    [Fact]
    public async Task GetMySessions_MarksCurrentWhenRefreshTokenMatches()
    {
        var userId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc);
        var currentId = Guid.NewGuid();
        var otherId = Guid.NewGuid();

        var tokens = new List<RefreshToken>
        {
            new()
            {
                RefreshTokenId = currentId,
                UserId = userId,
                TokenHash = "hash-current",
                CreatedAt = now.AddHours(-1),
                ExpiresAt = now.AddDays(7),
                CreatedByIp = "1.1.1.1"
            },
            new()
            {
                RefreshTokenId = otherId,
                UserId = userId,
                TokenHash = "hash-other",
                CreatedAt = now.AddHours(-2),
                ExpiresAt = now.AddDays(7),
                CreatedByIp = "2.2.2.2"
            }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetActiveRefreshTokensAsync(userId, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.HashRefreshToken("raw-current")).Returns("hash-current");

        var sut = CreateSut(
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            dateTime: dateTime.Object,
            tokenService: tokenService.Object);

        var result = await sut.GetMySessionsAsync("raw-current");

        result.Should().HaveCount(2);
        result.Single(s => s.SessionId == currentId).IsCurrent.Should().BeTrue();
        result.Single(s => s.SessionId == otherId).IsCurrent.Should().BeFalse();
    }

    [Fact]
    public async Task RevokeSession_OwnedActive_SetsRevokedAt()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc);
        var token = new RefreshToken
        {
            RefreshTokenId = sessionId,
            UserId = userId,
            TokenHash = "h",
            ExpiresAt = now.AddDays(1)
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetRefreshTokenByIdAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var currentUser = MockCurrentUser.CreateAuthenticated(userId);
        currentUser.Setup(x => x.IpAddress).Returns("9.9.9.9");

        var sut = CreateSut(users.Object, currentUser.Object, uow.Object, dateTime: dateTime.Object);

        await sut.RevokeSessionAsync(sessionId);

        token.RevokedAt.Should().Be(now);
        token.RevokedByIp.Should().Be("9.9.9.9");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RevokeSession_OtherUsersToken_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetRefreshTokenByIdAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RefreshToken
            {
                RefreshTokenId = sessionId,
                UserId = Guid.NewGuid(),
                TokenHash = "h",
                ExpiresAt = now.AddDays(1)
            });

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var sut = CreateSut(
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            dateTime: dateTime.Object);

        var act = () => sut.RevokeSessionAsync(sessionId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task RevokeOtherSessions_KeepsCurrentRevokesRest()
    {
        var userId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc);
        var current = new RefreshToken
        {
            RefreshTokenId = Guid.NewGuid(),
            UserId = userId,
            TokenHash = "hash-current",
            ExpiresAt = now.AddDays(7)
        };
        var other = new RefreshToken
        {
            RefreshTokenId = Guid.NewGuid(),
            UserId = userId,
            TokenHash = "hash-other",
            ExpiresAt = now.AddDays(7)
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetActiveRefreshTokensAsync(userId, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RefreshToken> { current, other });

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(now);

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(x => x.HashRefreshToken("raw-current")).Returns("hash-current");

        var sut = CreateSut(
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            uow.Object,
            dateTime: dateTime.Object,
            tokenService: tokenService.Object);

        await sut.RevokeOtherSessionsAsync("raw-current");

        current.RevokedAt.Should().BeNull();
        other.RevokedAt.Should().Be(now);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static UserProfileService CreateSut(
        IUserRepository users,
        ICurrentUser currentUser,
        IUnitOfWork? uow = null,
        IPasswordHasher? passwordHasher = null,
        IDateTime? dateTime = null,
        IFileStorage? fileStorage = null,
        ITokenService? tokenService = null) =>
        new(
            users,
            uow ?? Mock.Of<IUnitOfWork>(),
            currentUser,
            passwordHasher ?? Mock.Of<IPasswordHasher>(),
            dateTime ?? Mock.Of<IDateTime>(),
            fileStorage ?? Mock.Of<IFileStorage>(),
            tokenService ?? Mock.Of<ITokenService>(),
            new UpdateMyProfileValidator(),
            new UpdateTeacherBankValidator(),
            new UpdateTeacherTeachingWindowValidator(),
            new ChangeAvatarValidator(),
            new ChangePasswordValidator(),
            NullLogger<UserProfileService>.Instance);

    private static User CreateTeacher(Guid userId) => new()
    {
        UserId = userId,
        FullName = "GV A",
        Email = "gv@test.com",
        RoleId = 2,
        Role = new Role { RoleId = 2, RoleName = "Teacher" },
        Provider = "local",
        EmailVerified = true,
        TeacherProfile = new TeacherProfile
        {
            UserId = userId,
            BankAccountNumber = "123",
            BankName = "VCB",
            BankAccountHolderName = "GV A"
        }
    };

    private static User CreateStudent(Guid userId) => new()
    {
        UserId = userId,
        FullName = "HS B",
        Email = "hs@test.com",
        RoleId = 3,
        Role = new Role { RoleId = 3, RoleName = "Student" },
        Provider = "local",
        StudentProfile = new StudentProfile
        {
            UserId = userId,
            SchoolName = "THPT A",
            ParentName = "Phu huynh",
            ParentPhone = "0900000000",
            DateOfBirth = new DateTime(2008, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        }
    };
}
