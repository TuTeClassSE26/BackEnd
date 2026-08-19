using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class ScheduleServiceTests
{
    [Fact]
    public async Task GetCalendarConfig_EmptyClassId_ThrowsBadRequest()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object);

        var act = () => sut.GetCalendarConfigAsync(Guid.Empty);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("ClassId is required.");
    }

    [Fact]
    public async Task GetCalendarConfig_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.GetCalendarConfigAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task GetCalendarConfig_OwnerTeacher_ReturnsClassDurationAndWindow()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            ClassSettings = new ClassSettings
            {
                ClassId = classId,
                SessionDurationMinutes = 120
            },
            Teacher = new TeacherProfile
            {
                TeacherId = teacherId,
                UserId = userId,
                TeachingWindowStart = new TimeOnly(8, 0),
                TeachingWindowEnd = new TimeOnly(20, 0)
            }
        };

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Role = new Role { RoleId = 2, RoleName = RoleNames.Teacher },
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });

        var sut = CreateSut(classes.Object, users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetCalendarConfigAsync(classId);

        result.ClassId.Should().Be(classId);
        result.SessionDurationMinutes.Should().Be(120);
        result.TeachingWindow.Start.Should().Be("08:00");
        result.TeachingWindow.End.Should().Be("20:00");
    }

    [Fact]
    public async Task GetCalendarConfig_EnrolledStudent_ReturnsTeacherWindow()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            ClassSettings = new ClassSettings { ClassId = classId },
            Teacher = new TeacherProfile { TeacherId = teacherId }
        };

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);
        classes.Setup(x => x.ActiveEnrollmentExistsAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Role = new Role { RoleId = 3, RoleName = RoleNames.Student },
                StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
            });

        var sut = CreateSut(classes.Object, users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var result = await sut.GetCalendarConfigAsync(classId);

        result.SessionDurationMinutes.Should().Be(90);
        result.TeachingWindow.Start.Should().Be("07:00");
        result.TeachingWindow.End.Should().Be("21:00");
    }

    [Fact]
    public async Task GetCalendarConfig_Outsider_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity
            {
                ClassId = classId,
                TeacherId = Guid.NewGuid(),
                Teacher = new TeacherProfile()
            });

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Role = new Role { RoleId = 3, RoleName = RoleNames.Student },
                StudentProfile = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId }
            });

        classes.Setup(x => x.ActiveEnrollmentExistsAsync(classId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var sut = CreateSut(classes.Object, users.Object, MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.GetCalendarConfigAsync(classId);

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("You do not have access to this class.");
    }

    private static ScheduleService CreateSut(
        IClassRepository classes,
        IUserRepository users,
        ICurrentUser currentUser,
        IScheduleRepository? scheduleRepository = null,
        IValidator<CreateScheduleInput>? validator = null) =>
        new(
            scheduleRepository ?? Mock.Of<IScheduleRepository>(),
            classes,
            users,
            currentUser,
            validator ?? new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance);
}
