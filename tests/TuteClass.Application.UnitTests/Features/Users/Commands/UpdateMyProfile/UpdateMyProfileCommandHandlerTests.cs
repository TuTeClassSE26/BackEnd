using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Commands.UpdateMyProfile;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Users.Commands.UpdateMyProfile;

/// <summary>Unit tests cho UpdateMyProfileCommandHandler (cập nhật thông tin cá nhân).</summary>
public sealed class UpdateMyProfileCommandHandlerTests
{
    /// <summary>
    /// Trường hợp: chưa đăng nhập.
    /// Kết quả: UnauthorizedException.
    /// </summary>
    [Fact]
    public async Task Handle_Unauthenticated_ThrowsUnauthorized()
    {
        var handler = new UpdateMyProfileCommandHandler(
            Mock.Of<IUserRepository>(),
            Mock.Of<IUnitOfWork>(),
            MockCurrentUser.CreateAnonymous().Object);

        var act = () => handler.Handle(
            new UpdateMyProfileCommand("Name", null, null, null, null, null, null, null, null),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    /// <summary>
    /// Trường hợp: đã auth nhưng không tìm thấy user.
    /// Kết quả: NotFoundException.
    /// </summary>
    [Fact]
    public async Task Handle_UserNotFound_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users
            .Setup(x => x.GetByIdWithProfilesAsync(userId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var handler = new UpdateMyProfileCommandHandler(
            users.Object,
            Mock.Of<IUnitOfWork>(),
            MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => handler.Handle(
            new UpdateMyProfileCommand("Name", null, null, null, null, null, null, null, null),
            CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    /// <summary>
    /// Trường hợp: Teacher cập nhật FullName + bank.
    /// Kết quả: FullName/BankName đổi; SaveChanges được gọi 1 lần.
    /// </summary>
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

    /// <summary>
    /// Trường hợp: Student cập nhật school/parent/DOB.
    /// Kết quả: StudentProfile phản ánh giá trị mới.
    /// </summary>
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
        result.StudentProfile.DateOfBirth.Should().Be(dob);
    }

    /// <summary>
    /// Trường hợp: FullName/bank có khoảng trắng; Phone và BankAccountHolderName chỉ whitespace.
    /// Kết quả: Trim chuỗi hợp lệ; field chỉ whitespace → null.
    /// </summary>
    [Fact]
    public async Task Handle_TrimsAndNormalizesWhitespaceFields()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "Old",
            Email = "gv@test.com",
            Phone = "0900",
            Role = new Role { RoleId = 2, RoleName = "Teacher" },
            RoleId = 2,
            Provider = "local",
            TeacherProfile = new TeacherProfile
            {
                UserId = userId,
                BankName = "OLD",
                BankAccountNumber = "111",
                BankAccountHolderName = "OLD"
            }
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
            new UpdateMyProfileCommand("  Trimmed Name  ", "   ", "  222  ", "  VCB  ", "  ", null, null, null, null),
            CancellationToken.None);

        result.FullName.Should().Be("Trimmed Name");
        result.Phone.Should().BeNull();
        result.TeacherBank!.BankAccountNumber.Should().Be("222");
        result.TeacherBank.BankName.Should().Be("VCB");
        result.TeacherBank.BankAccountHolderName.Should().BeNull();
    }

    /// <summary>
    /// Trường hợp: Teacher gửi kèm field student (school/parent/DOB).
    /// Kết quả: chỉ cập nhật TeacherBank; StudentProfile vẫn null (ignore field sai role).
    /// </summary>
    [Fact]
    public async Task Handle_Teacher_IgnoresStudentFields()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "GV",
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
            new UpdateMyProfileCommand(
                "GV",
                null,
                "123",
                "ACB",
                "GV",
                new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                "ShouldIgnore",
                "ParentIgnore",
                "0900"),
            CancellationToken.None);

        result.TeacherBank.Should().NotBeNull();
        result.StudentProfile.Should().BeNull();
    }

    /// <summary>
    /// Trường hợp: Student gửi kèm field bank.
    /// Kết quả: cập nhật StudentProfile; TeacherBank vẫn null.
    /// </summary>
    [Fact]
    public async Task Handle_Student_IgnoresBankFields()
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

        var result = await handler.Handle(
            new UpdateMyProfileCommand("HS", null, "999", "VCB", "Holder", null, "School", "Parent", "0911"),
            CancellationToken.None);

        result.StudentProfile!.SchoolName.Should().Be("School");
        result.TeacherBank.Should().BeNull();
    }
}
