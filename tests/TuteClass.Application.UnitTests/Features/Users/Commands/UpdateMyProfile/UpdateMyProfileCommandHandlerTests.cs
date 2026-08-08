using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Commands.UpdateMyProfile;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Users.Commands.UpdateMyProfile;

public sealed class UpdateMyProfileCommandHandlerTests
{
    [Fact]
    public async Task Handle_Teacher_UpdatesBankFields()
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
            TeacherProfile = new TeacherProfile { UserId = userId }
        };

        var users = new Mock<IUserRepository>();
        users
            .Setup(x => x.GetByIdWithProfilesAsync(userId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new UpdateMyProfileCommandHandler(
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await handler.Handle(
            new UpdateMyProfileCommand("New Name", "0901", "999", "ACB", "NEW NAME", null, null, null, null),
            CancellationToken.None);

        result.FullName.Should().Be("New Name");
        result.TeacherBank!.BankName.Should().Be("ACB");
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_Student_UpdatesSchoolAndParent()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "HS",
            Email = "hs@test.com",
            Role = new Role { RoleId = 3, RoleName = "Student" },
            RoleId = 3,
            Provider = "local",
            StudentProfile = new StudentProfile { UserId = userId }
        };

        var users = new Mock<IUserRepository>();
        users
            .Setup(x => x.GetByIdWithProfilesAsync(userId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new UpdateMyProfileCommandHandler(
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object);

        var dob = new DateTime(2007, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var result = await handler.Handle(
            new UpdateMyProfileCommand("HS New", null, null, null, null, dob, "THCS B", "Parent", "0911"),
            CancellationToken.None);

        result.StudentProfile!.SchoolName.Should().Be("THCS B");
        result.StudentProfile.ParentName.Should().Be("Parent");
    }
}
