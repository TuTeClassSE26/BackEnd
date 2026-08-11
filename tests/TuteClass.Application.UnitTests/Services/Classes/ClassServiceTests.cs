using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Application.Services.Classes.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class ClassServiceTests
{
    [Fact]
    public async Task GenerateInvitation_TeacherOwnsClass_CreatesInvitation()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var expiresAt = new DateTime(2026, 8, 12, 0, 0, 0, DateTimeKind.Utc);

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId });
        classes.Setup(x => x.InviteCodeExistsAsync("12345678", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        classes.Setup(x => x.InviteTokenExistsAsync("token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });

        var tokens = new Mock<ISecureTokenGenerator>();
        tokens.Setup(x => x.GenerateNumericCode(8)).Returns("12345678");
        tokens.Setup(x => x.GenerateToken(48)).Returns("token");

        var links = new Mock<IAuthLinkBuilder>();
        links.Setup(x => x.BuildClassInvitationLink("token")).Returns("http://localhost:8081/join-class?token=token");

        var uow = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            classes.Object,
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            tokens.Object,
            links.Object);

        var result = await sut.GenerateInvitationAsync(
            classId,
            new GenerateClassInvitationInput(10, expiresAt));

        result.ClassId.Should().Be(classId);
        result.InviteCode.Should().Be("12345678");
        result.InviteToken.Should().Be("token");
        result.InviteLink.Should().Be("http://localhost:8081/join-class?token=token");
        result.MaxUses.Should().Be(10);
        result.UsedCount.Should().Be(0);
        result.ExpiresAt.Should().Be(expiresAt);
        result.IsActive.Should().BeTrue();
        result.CreatedByUserId.Should().Be(userId);

        classes.Verify(x => x.AddInvitationAsync(
            It.Is<ClassInvitation>(i =>
                i.ClassId == classId &&
                i.InviteCode == "12345678" &&
                i.InviteToken == "token" &&
                i.MaxUses == 10 &&
                i.CreatedByUserId == userId),
            It.IsAny<CancellationToken>()),
            Times.Once);
        uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GenerateInvitation_NonTeacher_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { UserId = userId });

        var sut = CreateSut(userRepository: users.Object, currentUser: MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GenerateInvitationAsync(
            Guid.NewGuid(),
            new GenerateClassInvitationInput(null, null));

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Only teachers can generate class invitations.");
    }

    [Fact]
    public async Task GenerateInvitation_ClassBelongsToAnotherTeacher_ThrowsUnauthorized()
    {
        var userId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = userId }
            });

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = Guid.NewGuid() });

        var sut = CreateSut(classes.Object, users.Object, currentUser: MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GenerateInvitationAsync(
            classId,
            new GenerateClassInvitationInput(null, null));

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("You can only generate invitations for your own classes.");
    }

    [Fact]
    public async Task GenerateInvitation_InvalidMaxUses_ThrowsValidationException()
    {
        var sut = CreateSut();

        var act = () => sut.GenerateInvitationAsync(
            Guid.NewGuid(),
            new GenerateClassInvitationInput(0, null));

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
    }

    private static ClassService CreateSut(
        IClassRepository? classRepository = null,
        IUserRepository? userRepository = null,
        IUnitOfWork? unitOfWork = null,
        ICurrentUser? currentUser = null,
        ISecureTokenGenerator? tokenGenerator = null,
        IAuthLinkBuilder? authLinkBuilder = null)
    {
        var dateTime = new Mock<IDateTime>();
        dateTime.Setup(x => x.UtcNow).Returns(new DateTime(2026, 8, 11, 0, 0, 0, DateTimeKind.Utc));

        return new ClassService(
            classRepository ?? Mock.Of<IClassRepository>(),
            userRepository ?? Mock.Of<IUserRepository>(),
            unitOfWork ?? Mock.Of<IUnitOfWork>(),
            currentUser ?? MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object,
            tokenGenerator ?? Mock.Of<ISecureTokenGenerator>(),
            authLinkBuilder ?? Mock.Of<IAuthLinkBuilder>(),
            new GenerateClassInvitationValidator(dateTime.Object),
            Mock.Of<ILogger<ClassService>>());
    }
}
