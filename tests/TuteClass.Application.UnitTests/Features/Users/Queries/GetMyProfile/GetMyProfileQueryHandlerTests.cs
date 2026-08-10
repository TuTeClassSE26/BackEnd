using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Queries.GetMyProfile;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Users.Queries.GetMyProfile;

/// <summary>Unit tests cho GetMyProfileQueryHandler (xem thông tin cá nhân).</summary>
public sealed class GetMyProfileQueryHandlerTests
{
    /// <summary>
    /// Trường hợp: user chưa đăng nhập (anonymous).
    /// Kết quả: ném UnauthorizedException.
    /// </summary>
    [Fact]
    public async Task Handle_Unauthenticated_ThrowsUnauthorized()
    {
        var users = new Mock<IUserRepository>();
        var handler = new GetMyProfileQueryHandler(users.Object, MockCurrentUser.CreateAnonymous().Object);

        var act = () => handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    /// <summary>
    /// Trường hợp: đã auth nhưng userId không có trong DB.
    /// Kết quả: ném NotFoundException.
    /// </summary>
    [Fact]
    public async Task Handle_UserNotFound_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var handler = new GetMyProfileQueryHandler(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    /// <summary>
    /// Trường hợp: Teacher có TeacherProfile (bank).
    /// Kết quả: DTO có TeacherBank đủ field; StudentProfile = null; map đúng FullName/Email/Phone/Avatar/Role…
    /// </summary>
    [Fact]
    public async Task Handle_Teacher_ReturnsBankFields()
    {
        var userId = Guid.NewGuid();
        var user = CreateTeacher(userId);

        var users = new Mock<IUserRepository>();
        users
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new GetMyProfileQueryHandler(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.FullName.Should().Be("GV A");
        result.Email.Should().Be("gv@test.com");
        result.Phone.Should().Be("0901111111");
        result.AvatarUrl.Should().Be("stub://avatar.png");
        result.RoleName.Should().Be("Teacher");
        result.EmailVerified.Should().BeTrue();
        result.Provider.Should().Be("local");
        result.TeacherBank!.BankName.Should().Be("VCB");
        result.TeacherBank.BankAccountNumber.Should().Be("123");
        result.TeacherBank.BankAccountHolderName.Should().Be("GV A");
        result.StudentProfile.Should().BeNull();
    }

    /// <summary>
    /// Trường hợp: Student có StudentProfile.
    /// Kết quả: DTO có SchoolName/Parent/DateOfBirth; TeacherBank = null.
    /// </summary>
    [Fact]
    public async Task Handle_Student_ReturnsSchoolAndParent()
    {
        var userId = Guid.NewGuid();
        var user = CreateStudent(userId);

        var users = new Mock<IUserRepository>();
        users
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new GetMyProfileQueryHandler(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.StudentProfile!.SchoolName.Should().Be("THPT A");
        result.StudentProfile.ParentName.Should().Be("Phu huynh");
        result.StudentProfile.ParentPhone.Should().Be("0900000000");
        result.StudentProfile.DateOfBirth.Should().Be(new DateTime(2008, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        result.TeacherBank.Should().BeNull();
    }

    /// <summary>
    /// Trường hợp: user không có TeacherProfile/StudentProfile (vd. Admin).
    /// Kết quả: RoleName đúng; TeacherBank và StudentProfile đều null.
    /// </summary>
    [Fact]
    public async Task Handle_UserWithoutProfiles_ReturnsNullRoleExtras()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "Admin",
            Email = "admin@test.com",
            RoleId = 1,
            Role = new Role { RoleId = 1, RoleName = "Admin" },
            Provider = "local",
            EmailVerified = true
        };

        var users = new Mock<IUserRepository>();
        users
            .Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var handler = new GetMyProfileQueryHandler(users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.RoleName.Should().Be("Admin");
        result.TeacherBank.Should().BeNull();
        result.StudentProfile.Should().BeNull();
    }

    private static User CreateTeacher(Guid userId) => new()
    {
        UserId = userId,
        FullName = "GV A",
        Email = "gv@test.com",
        Phone = "0901111111",
        AvatarUrl = "stub://avatar.png",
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
