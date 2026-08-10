using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.Commands.Register;
using TuteClass.Domain.Entities.Users;
using Xunit;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.Register;

public sealed class RegisterCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IPasswordHasher> _passwordHasherMock = new();
    private readonly Mock<ILogger<RegisterCommandHandler>> _loggerMock = new();

    private readonly RegisterCommandHandler _sut;

    public RegisterCommandHandlerTests()
    {
        _sut = new RegisterCommandHandler(
            _userRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _passwordHasherMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task Handle_StudentRegistration_ShouldCreateUnverifiedUserAndStudentProfile()
    {
        // Arrange
        var command = new RegisterCommand("Test Student", "student@tuteclass.com", "Password123!", "Student");
        _userRepositoryMock.Setup(x => x.GetByEmailAsync("student@tuteclass.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var studentRole = new Role { RoleId = 3, RoleName = "Student" };
        _userRepositoryMock.Setup(x => x.GetRoleByNameAsync("Student", It.IsAny<CancellationToken>()))
            .ReturnsAsync(studentRole);

        _passwordHasherMock.Setup(x => x.Hash("Password123!"))
            .Returns("hashed_Password123!");

        // Act
        var result = await _sut.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Email.Should().Be("student@tuteclass.com");
        result.FullName.Should().Be("Test Student");
        result.RoleName.Should().Be("Student");

        _userRepositoryMock.Verify(x => x.AddAsync(
            It.Is<User>(u => u.Email == "student@tuteclass.com" &&
                             u.PasswordHash == "hashed_Password123!" &&
                             !u.EmailVerified &&
                             u.StudentProfile != null &&
                             u.TeacherProfile == null &&
                             u.RoleId == 3),
            It.IsAny<CancellationToken>()), Times.Once);

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_AdminRegistrationAttempt_ShouldThrowBadRequestException()
    {
        // Arrange
        var command = new RegisterCommand("Admin User", "admin@tuteclass.com", "Password123!", "Admin");
        var adminRole = new Role { RoleId = 1, RoleName = "Admin" };
        _userRepositoryMock.Setup(x => x.GetRoleByNameAsync("Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(adminRole);

        // Act
        var act = async () => await _sut.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Admin*");
        _userRepositoryMock.Verify(
            x => x.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_DuplicateEmail_ShouldThrowConflictException()
    {
        var command = new RegisterCommand("Test Student", "DUPLICATE@TUTECLASS.COM", "Password123!", "Student");
        _userRepositoryMock.Setup(x => x.GetByEmailAsync("duplicate@tuteclass.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Email = "duplicate@tuteclass.com" });

        var act = async () => await _sut.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("*already exists*");
    }

    [Fact]
    public async Task Handle_NullRole_ShouldDefaultToStudent()
    {
        var command = new RegisterCommand("Default Student", "default@test.com", "Password123!", null);
        var studentRole = new Role { RoleId = 3, RoleName = "Student" };
        _userRepositoryMock.Setup(x => x.GetRoleByNameAsync("Student", It.IsAny<CancellationToken>()))
            .ReturnsAsync(studentRole);
        _passwordHasherMock.Setup(x => x.Hash(command.Password)).Returns("student_hash");

        var result = await _sut.Handle(command, CancellationToken.None);

        result.RoleName.Should().Be("Student");
        _userRepositoryMock.Verify(x => x.AddAsync(
            It.Is<User>(user => user.RoleId == 3 && user.StudentProfile != null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_TeacherRegistration_ShouldCreateUnverifiedUserAndTeacherProfile()
    {
        var command = new RegisterCommand("Test Teacher", "teacher@test.com", "Password123!", "Teacher");
        var teacherRole = new Role { RoleId = 2, RoleName = "Teacher" };
        _userRepositoryMock.Setup(x => x.GetRoleByNameAsync("Teacher", It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherRole);
        _passwordHasherMock.Setup(x => x.Hash(command.Password)).Returns("teacher_hash");

        var result = await _sut.Handle(command, CancellationToken.None);

        result.RoleName.Should().Be("Teacher");
        _userRepositoryMock.Verify(x => x.AddAsync(
            It.Is<User>(user => user.RoleId == 2 &&
                                !user.EmailVerified &&
                                user.TeacherProfile != null &&
                                user.StudentProfile == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_MixedCaseEmail_ShouldNormalizeBeforeLookupAndPersistence()
    {
        var command = new RegisterCommand("Mixed Case", "  Mixed.Case@Example.COM ", "Password123!", "Student");
        var studentRole = new Role { RoleId = 3, RoleName = "Student" };
        _userRepositoryMock.Setup(x => x.GetRoleByNameAsync("Student", It.IsAny<CancellationToken>()))
            .ReturnsAsync(studentRole);
        _passwordHasherMock.Setup(x => x.Hash(command.Password)).Returns("mixed_hash");

        var result = await _sut.Handle(command, CancellationToken.None);

        result.Email.Should().Be("mixed.case@example.com");
        _userRepositoryMock.Verify(x => x.GetByEmailAsync(
            "mixed.case@example.com",
            It.IsAny<CancellationToken>()), Times.Once);
        _userRepositoryMock.Verify(x => x.AddAsync(
            It.Is<User>(user => user.Email == "mixed.case@example.com"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
