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
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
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

    [Fact]
    public async Task GetSession_OwnerTeacher_ReturnsDetailWithLesson()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Lesson = new Lesson
        {
            LessonId = Guid.NewGuid(),
            SessionId = session.SessionId,
            Title = "Quadratic equations",
            ContentSummary = "Practice",
            TeacherNote = "Bring calculators"
        };
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var users = CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId));
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var result = await sut.GetSessionAsync(session.SessionId);

        result.SessionId.Should().Be(session.SessionId);
        result.ClassName.Should().Be(session.Class.ClassName);
        result.SubjectName.Should().Be(session.Class.Subject.SubjectName);
        result.Lesson.Should().NotBeNull();
        result.Lesson!.Title.Should().Be("Quadratic equations");
    }

    [Fact]
    public async Task GetSession_EnrolledStudent_ReturnsDetailWithNullLesson()
    {
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var session = CreateSession();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var users = CreateUserRepository(new User
        {
            UserId = userId,
            StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId }
        });
        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.ActiveEnrollmentExistsAsync(session.ClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var sut = CreateSut(
            classes.Object,
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var result = await sut.GetSessionAsync(session.SessionId);

        result.Lesson.Should().BeNull();
    }

    [Fact]
    public async Task GetSession_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.GetSessionAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task GetSession_SoftDeletedOrMissing_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var users = CreateUserRepository(CreateTeacherUser(userId, Guid.NewGuid()));
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(sessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassSession?)null);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.GetSessionAsync(sessionId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetSession_Outsider_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var users = CreateUserRepository(CreateTeacherUser(userId, Guid.NewGuid()));
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.GetSessionAsync(session.SessionId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UpdateSession_ValidRequest_UpdatesAndSaves()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                session.Class.TeacherId,
                session.SessionId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var users = CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId));
        var unitOfWork = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);
        var start = Utc(2026, 8, 20, 1, 0);
        var input = new UpdateSessionInput(
            start,
            start.AddMinutes(90),
            " Room 202 ",
            " https://meet.example.com/class ");

        var result = await sut.UpdateSessionAsync(session.SessionId, input);

        result.StartDateTime.Should().Be(start);
        result.Location.Should().Be("Room 202");
        result.MeetingLink.Should().Be("https://meet.example.com/class");
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Completed")]
    [InlineData("Cancelled")]
    public async Task UpdateSession_NonScheduledStatus_ThrowsBadRequest(string status)
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = status;
        var (sut, _) = CreateUpdateSut(userId, session);
        var start = Utc(2026, 8, 20, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start.AddMinutes(90), null, null));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("Schedule.Session.InvalidStatus");
    }

    [Fact]
    public async Task UpdateSession_DurationMismatch_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var (sut, _) = CreateUpdateSut(userId, session);
        var start = Utc(2026, 8, 20, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start.AddMinutes(60), null, null));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be(TeachingScheduleConstraints.DurationMismatchCode);
    }

    [Fact]
    public async Task UpdateSession_OutsideTeachingWindow_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var (sut, _) = CreateUpdateSut(userId, session);
        var start = Utc(2026, 8, 19, 23, 0);

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start.AddMinutes(90), null, null));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be(TeachingScheduleConstraints.OutsideTeachingWindowCode);
    }

    [Fact]
    public async Task UpdateSession_Overlap_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var (sut, schedules) = CreateUpdateSut(userId, session);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                session.Class.TeacherId,
                session.SessionId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var start = Utc(2026, 8, 20, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start.AddMinutes(90), null, null));

        var exception = await act.Should().ThrowAsync<ConflictException>();
        exception.Which.Code.Should().Be("Schedule.Session.Overlap");
    }

    [Fact]
    public async Task UpdateSession_Student_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var users = CreateUserRepository(new User
        {
            UserId = userId,
            StudentProfile = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId }
        });
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);
        var start = Utc(2026, 8, 20, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start.AddMinutes(90), null, null));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UpdateSession_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAnonymous().Object);
        var start = Utc(2026, 8, 20, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            Guid.NewGuid(),
            new UpdateSessionInput(start, start.AddMinutes(90), null, null));

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task UpdateSession_SoftDeletedOrMissing_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var users = CreateUserRepository(CreateTeacherUser(userId, Guid.NewGuid()));
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(sessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassSession?)null);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);
        var start = Utc(2026, 8, 20, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            sessionId,
            new UpdateSessionInput(start, start.AddMinutes(90), null, null));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private static (ScheduleService Sut, Mock<IScheduleRepository> Schedules) CreateUpdateSut(
        Guid userId,
        ClassSession session)
    {
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var users = CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId));
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);
        return (sut, schedules);
    }

    private static Mock<IUserRepository> CreateUserRepository(User user)
    {
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(user.UserId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        return users;
    }

    private static User CreateTeacherUser(Guid userId, Guid teacherId)
        => new()
        {
            UserId = userId,
            Role = new Role { RoleId = 2, RoleName = RoleNames.Teacher },
            TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
        };

    private static ClassSession CreateSession()
    {
        var classId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        return new ClassSession
        {
            SessionId = Guid.NewGuid(),
            ClassId = classId,
            StartDateTime = Utc(2026, 8, 20, 1, 0),
            EndDateTime = Utc(2026, 8, 20, 2, 30),
            Status = SessionStatus.Scheduled.ToString(),
            Class = new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Math 9A",
                Subject = new Subject { SubjectName = "Math" },
                Teacher = new TeacherProfile
                {
                    TeacherId = teacherId,
                    TeachingWindowStart = new TimeOnly(7, 0),
                    TeachingWindowEnd = new TimeOnly(21, 0)
                },
                ClassSettings = new ClassSettings
                {
                    ClassId = classId,
                    SessionDurationMinutes = 90
                }
            }
        };
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute)
        => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static ScheduleService CreateSut(
        IClassRepository classes,
        IUserRepository users,
        ICurrentUser currentUser,
        IScheduleRepository? scheduleRepository = null,
        IUnitOfWork? unitOfWork = null,
        IValidator<UpdateSessionInput>? updateValidator = null,
        IValidator<CreateScheduleInput>? createValidator = null) =>
        new(
            scheduleRepository ?? Mock.Of<IScheduleRepository>(),
            classes,
            users,
            unitOfWork ?? Mock.Of<IUnitOfWork>(),
            updateValidator ?? new UpdateSessionInputValidator(),
            currentUser,
            createValidator ?? new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance);
}

