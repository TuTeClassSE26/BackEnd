using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Queries.GetMyProfile;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Users.Queries.GetMyProfile;

public sealed class GetMyProfileQueryHandlerTests
{
    [Fact]
    public async Task Handle_Unauthenticated_ThrowsUnauthorized()
    {
        var users = new Mock<IUserRepository>();
        var handler = new GetMyProfileQueryHandler(users.Object, MockCurrentUser.CreateAnonymous().Object);

        var act = () => handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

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
        result.TeacherBank!.BankName.Should().Be("VCB");
        result.StudentProfile.Should().BeNull();
    }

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
        result.TeacherBank.Should().BeNull();
    }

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
