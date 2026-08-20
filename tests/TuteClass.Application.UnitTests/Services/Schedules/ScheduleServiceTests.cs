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
    public async Task UpdateSession_CustomDuration_Succeeds()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var (sut, _) = CreateUpdateSut(userId, session);
        var start = Utc(2026, 8, 20, 1, 0);

        var result = await sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start.AddMinutes(120), null, null));

        result.StartDateTime.Should().Be(start);
        result.EndDateTime.Should().Be(start.AddMinutes(120));
    }

    [Fact]
    public async Task UpdateSession_EndNotAfterStart_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var (sut, _) = CreateUpdateSut(userId, session);
        var start = Utc(2026, 8, 20, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start, null, null));

        await act.Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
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

    [Fact]
    public async Task UpdatePattern_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.UpdatePatternAsync(Guid.NewGuid(), SameDowInput(new DateTime(2026, 8, 24)));

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task UpdatePattern_MissingPattern_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var users = CreateUserRepository(CreateTeacherUser(userId, Guid.NewGuid()));
        var schedules = new Mock<IScheduleRepository>();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.UpdatePatternAsync(Guid.NewGuid(), SameDowInput(new DateTime(2026, 8, 24)));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task UpdatePattern_NonOwner_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var users = CreateUserRepository(CreateTeacherUser(userId, Guid.NewGuid()));
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetPatternWithClassAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pattern);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.UpdatePatternAsync(pattern.PatternId, SameDowInput(pattern.StartDate));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UpdatePattern_SameWeekdays_UpdatesFutureScheduledInPlace()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var monday = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var wednesday = CreatePatternSession(pattern, pattern.StartDate.AddDays(2), SessionStatus.Scheduled);
        var completed = CreatePatternSession(pattern, pattern.StartDate.AddDays(7), SessionStatus.Completed);
        completed.Lesson = new Lesson { Title = "Kept lesson" };
        var (sut, schedules, unitOfWork) = CreatePatternSut(userId, pattern, [monday, wednesday, completed]);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            SameDowInput(pattern.StartDate, startTime: "09:00", endTime: "10:30"));

        result.ClosedPatternId.Should().BeNull();
        result.PatternId.Should().Be(pattern.PatternId);
        result.UpdatedCount.Should().Be(2);
        result.KeptCount.Should().Be(1);
        monday.StartDateTime.Hour.Should().Be(2); // 09:00 VN = 02:00 UTC
        completed.StartDateTime.Hour.Should().Be(8);
        pattern.StartTime.Should().Be("09:00");
        pattern.EndDate.Should().BeNull();
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        schedules.Verify(x => x.AddPattern(It.IsAny<SchedulePattern>()), Times.Never);
    }

    [Fact]
    public async Task UpdatePattern_SameWeekdays_UnspecifiedEndDate_StoresUtcKind()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var monday = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var (sut, _, _) = CreatePatternSut(userId, pattern, [monday]);
        var unspecifiedEnd = new DateTime(2026, 10, 1); // Kind=Unspecified (date-only payload)

        await sut.UpdatePatternAsync(
            pattern.PatternId,
            new UpdatePatternInput(
                [DayOfWeek.Monday, DayOfWeek.Wednesday],
                "09:00",
                "10:30",
                "UntilDate",
                null,
                unspecifiedEnd,
                "Phòng 202",
                null,
                pattern.StartDate,
                null));

        pattern.EndDate.Should().NotBeNull();
        pattern.EndDate!.Value.Kind.Should().Be(DateTimeKind.Utc);
        pattern.EndDate.Value.Date.Should().Be(new DateTime(2026, 10, 1));
    }

    [Fact]
    public async Task UpdatePattern_ChangeWeekdays_ClosesOldPatternAndCreatesNew()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var monday = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var completed = CreatePatternSession(pattern, pattern.StartDate.AddDays(-7), SessionStatus.Completed);
        var (sut, schedules, _) = CreatePatternSut(userId, pattern, [monday, completed]);
        SchedulePattern? created = null;
        schedules.Setup(x => x.AddPattern(It.IsAny<SchedulePattern>()))
            .Callback<SchedulePattern>(item => created = item);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            new UpdatePatternInput(
                [DayOfWeek.Tuesday],
                "08:00",
                "09:30",
                "Occurrences",
                2,
                null,
                "Phòng mới",
                null,
                pattern.StartDate,
                null));

        result.ClosedPatternId.Should().Be(pattern.PatternId);
        created.Should().NotBeNull();
        result.PatternId.Should().Be(created!.PatternId);
        pattern.EndDate.Should().Be(pattern.StartDate.AddDays(-1));
        pattern.EndDate!.Value.Kind.Should().Be(DateTimeKind.Utc);
        created.StartDate.Kind.Should().Be(DateTimeKind.Utc);
        pattern.DaysOfWeek.Should().Be("Monday,Wednesday");
        monday.Status.Should().Be(SessionStatus.Cancelled.ToString());
        completed.Status.Should().Be(SessionStatus.Completed.ToString());
        schedules.Verify(x => x.AddSessions(It.Is<IEnumerable<ClassSession>>(items => items.Count() == 2)), Times.Once);
    }

    [Fact]
    public async Task UpdatePattern_Overlap_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var monday = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var (sut, schedules, _) = CreatePatternSut(userId, pattern, [monday]);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                pattern.Class.TeacherId,
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => sut.UpdatePatternAsync(pattern.PatternId, SameDowInput(pattern.StartDate));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(ex => ex.Code == "Schedule.Session.Overlap");
    }

    [Fact]
    public async Task GetPattern_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.GetPatternAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task GetPattern_Missing_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetPatternWithClassAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SchedulePattern?)null);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, Guid.NewGuid())).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.GetPatternAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task GetPattern_NonParticipant_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetPatternWithClassAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pattern);
        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdWithDetailsAsync(pattern.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pattern.Class);
        var sut = CreateSut(
            classes.Object,
            CreateUserRepository(CreateTeacherUser(userId, Guid.NewGuid())).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.GetPatternAsync(pattern.PatternId);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetPattern_Owner_ReturnsDialectAndLocationFromRepresentative()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var representative = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        representative.Location = "Phòng Recurring Edit";
        representative.MeetingLink = "https://meet.example.com/class";

        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetPatternWithClassAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pattern);
        schedules.Setup(x => x.GetRepresentativeSessionForPatternAsync(
                pattern.PatternId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(representative);

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdWithDetailsAsync(pattern.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pattern.Class);

        var sut = CreateSut(
            classes.Object,
            CreateUserRepository(CreateTeacherUser(userId, pattern.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var result = await sut.GetPatternAsync(pattern.PatternId);

        result.PatternId.Should().Be(pattern.PatternId);
        result.DaysOfWeek.Should().Equal(DayOfWeek.Monday, DayOfWeek.Wednesday);
        result.RepeatType.Should().Be("Occurrences");
        result.StartTime.Should().Be("08:00");
        result.EndTime.Should().Be("09:30");
        result.Occurrences.Should().Be(4);
        result.Location.Should().Be("Phòng Recurring Edit");
        result.MeetingLink.Should().Be("https://meet.example.com/class");
    }

    [Fact]
    public async Task ConvertToRecurring_Unauthenticated_ThrowsUnauthorized()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.ConvertToRecurringAsync(Guid.NewGuid(), ConvertInput(new DateTime(2026, 8, 24)));

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task ConvertToRecurring_NonOwner_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.PatternId = null;
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, Guid.NewGuid())).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.ConvertToRecurringAsync(session.SessionId, ConvertInput(session.StartDateTime.Date));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task ConvertToRecurring_Completed_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = SessionStatus.Completed.ToString();
        var (sut, _) = CreateUpdateSut(userId, session);

        var act = () => sut.ConvertToRecurringAsync(session.SessionId, ConvertInput(session.StartDateTime.Date));

        await act.Should().ThrowAsync<BadRequestException>()
            .Where(ex => ex.Code == "Schedule.Session.InvalidStatus");
    }

    [Fact]
    public async Task ConvertToRecurring_AlreadyRecurring_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.PatternId = Guid.NewGuid();
        var (sut, _) = CreateUpdateSut(userId, session);

        var act = () => sut.ConvertToRecurringAsync(session.SessionId, ConvertInput(session.StartDateTime.Date));

        await act.Should().ThrowAsync<BadRequestException>()
            .Where(ex => ex.Code == "Schedule.Session.AlreadyRecurring");
    }

    [Fact]
    public async Task ConvertToRecurring_Overlap_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.PatternId = null;
        session.StartDateTime = Utc(2026, 8, 24, 8, 0);
        session.EndDateTime = Utc(2026, 8, 24, 9, 30);
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                session.Class.TeacherId,
                session.SessionId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var unitOfWork = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);

        var act = () => sut.ConvertToRecurringAsync(
            session.SessionId,
            ConvertInput(session.StartDateTime.Date, occurrences: 2));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(ex => ex.Code == "Schedule.Session.Overlap");
    }

    [Fact]
    public async Task ConvertToRecurring_AttachesPattern_DoesNotDuplicateSourceDay()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.PatternId = null;
        session.StartDateTime = Utc(2026, 8, 24, 8, 0);
        session.EndDateTime = Utc(2026, 8, 24, 9, 30);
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
        SchedulePattern? createdPattern = null;
        IEnumerable<ClassSession>? createdSessions = null;
        schedules.Setup(x => x.AddPattern(It.IsAny<SchedulePattern>()))
            .Callback<SchedulePattern>(item => createdPattern = item);
        schedules.Setup(x => x.AddSessions(It.IsAny<IEnumerable<ClassSession>>()))
            .Callback<IEnumerable<ClassSession>>(items => createdSessions = items.ToList());
        var unitOfWork = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);

        var result = await sut.ConvertToRecurringAsync(
            session.SessionId,
            ConvertInput(session.StartDateTime.Date, occurrences: 4));

        createdPattern.Should().NotBeNull();
        createdPattern!.StartDate.Kind.Should().Be(DateTimeKind.Utc);
        createdPattern.EndDate.Should().BeNull();
        session.PatternId.Should().Be(createdPattern.PatternId);
        session.StartDateTime.Should().Be(Utc(2026, 8, 24, 12, 0)); // 19:00 VN = 12:00 UTC
        session.Location.Should().Be("Phòng 202");
        createdSessions.Should().NotBeNull();
        createdSessions!.Should().HaveCount(3);
        createdSessions.Should().OnlyContain(s => s.StartDateTime.Date != session.StartDateTime.Date);
        result.PatternId.Should().Be(createdPattern.PatternId);
        result.SourceSessionId.Should().Be(session.SessionId);
        result.GeneratedSessionsCount.Should().Be(4);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConvertToRecurring_UnspecifiedDateOnly_StoresPatternDatesAsUtc()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.PatternId = null;
        session.StartDateTime = Utc(2026, 8, 20, 8, 0); // Thursday
        session.EndDateTime = Utc(2026, 8, 20, 9, 30);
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
        SchedulePattern? createdPattern = null;
        schedules.Setup(x => x.AddPattern(It.IsAny<SchedulePattern>()))
            .Callback<SchedulePattern>(item => createdPattern = item);
        var unitOfWork = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);

        // Simulate JSON date-only bind → Kind=Unspecified
        var unspecifiedStart = new DateTime(2026, 8, 20);
        var unspecifiedEnd = new DateTime(2026, 10, 1);

        await sut.ConvertToRecurringAsync(
            session.SessionId,
            new ConvertToRecurringInput(
                [DayOfWeek.Thursday],
                "19:30",
                "21:00",
                unspecifiedStart,
                "UntilDate",
                null,
                unspecifiedEnd,
                "Phòng A",
                null));

        createdPattern.Should().NotBeNull();
        createdPattern!.StartDate.Kind.Should().Be(DateTimeKind.Utc);
        createdPattern.EndDate.Should().NotBeNull();
        createdPattern.EndDate!.Value.Kind.Should().Be(DateTimeKind.Utc);
        createdPattern.StartDate.Date.Should().Be(new DateTime(2026, 8, 20));
        createdPattern.EndDate.Value.Date.Should().Be(new DateTime(2026, 10, 1));
        unspecifiedStart.Kind.Should().Be(DateTimeKind.Unspecified);
        unspecifiedEnd.Kind.Should().Be(DateTimeKind.Unspecified);
        session.StartDateTime.Should().Be(Utc(2026, 8, 20, 12, 30)); // 19:30 VN
        session.EndDateTime.Should().Be(Utc(2026, 8, 20, 14, 0));   // 21:00 VN
    }

    [Fact]
    public async Task ConvertToRecurring_Saturday1930Vn_StoresUtc1230()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.PatternId = null;
        session.StartDateTime = Utc(2026, 8, 22, 8, 0); // Saturday
        session.EndDateTime = Utc(2026, 8, 22, 9, 30);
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
        IEnumerable<ClassSession>? createdSessions = null;
        schedules.Setup(x => x.AddSessions(It.IsAny<IEnumerable<ClassSession>>()))
            .Callback<IEnumerable<ClassSession>>(items => createdSessions = items.ToList());
        var unitOfWork = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);

        await sut.ConvertToRecurringAsync(
            session.SessionId,
            new ConvertToRecurringInput(
                [DayOfWeek.Saturday],
                "19:30",
                "21:00",
                new DateTime(2026, 8, 22),
                "Occurrences",
                5,
                null,
                "Phòng A",
                null));

        session.StartDateTime.Should().Be(Utc(2026, 8, 22, 12, 30));
        session.EndDateTime.Should().Be(Utc(2026, 8, 22, 14, 0));
        session.StartDateTime.Kind.Should().Be(DateTimeKind.Utc);
        createdSessions.Should().NotBeNull();
        createdSessions!.Should().OnlyContain(s =>
            s.StartDateTime.Hour == 12 && s.StartDateTime.Minute == 30);
    }

    private static ConvertToRecurringInput ConvertInput(
        DateTime startDate,
        int occurrences = 4,
        string startTime = "19:00",
        string endTime = "20:30")
        => new(
            [DayOfWeek.Monday, DayOfWeek.Wednesday],
            startTime,
            endTime,
            startDate,
            "Occurrences",
            occurrences,
            null,
            "Phòng 202",
            null);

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

    private static (ScheduleService Sut, Mock<IScheduleRepository> Schedules, Mock<IUnitOfWork> UnitOfWork) CreatePatternSut(
        Guid userId,
        SchedulePattern pattern,
        List<ClassSession> sessions)
    {
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetPatternWithClassAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pattern);
        schedules.Setup(x => x.GetSessionsByPatternIdAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sessions);
        var unitOfWork = new Mock<IUnitOfWork>();
        var users = CreateUserRepository(CreateTeacherUser(userId, pattern.Class.TeacherId));
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);
        return (sut, schedules, unitOfWork);
    }

    private static UpdatePatternInput SameDowInput(
        DateTime effectiveFrom,
        string startTime = "08:00",
        string endTime = "09:30")
        => new(
            [DayOfWeek.Monday, DayOfWeek.Wednesday],
            startTime,
            endTime,
            "Occurrences",
            4,
            null,
            "Phòng 202",
            null,
            effectiveFrom,
            null);

    private static SchedulePattern CreatePattern()
    {
        var classId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        return new SchedulePattern
        {
            PatternId = Guid.NewGuid(),
            ClassId = classId,
            DaysOfWeek = "Monday,Wednesday",
            StartTime = "08:00",
            EndTime = "09:30",
            StartDate = new DateTime(2026, 8, 24),
            RepeatEndType = "Occurrences",
            Occurrences = 4,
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

    private static ClassSession CreatePatternSession(
        SchedulePattern pattern,
        DateTime date,
        SessionStatus status)
        => new()
        {
            SessionId = Guid.NewGuid(),
            ClassId = pattern.ClassId,
            PatternId = pattern.PatternId,
            StartDateTime = new DateTime(date.Year, date.Month, date.Day, 8, 0, 0, DateTimeKind.Utc),
            EndDateTime = new DateTime(date.Year, date.Month, date.Day, 9, 30, 0, DateTimeKind.Utc),
            Status = status.ToString(),
            Class = pattern.Class,
            Lesson = new Lesson { Title = string.Empty }
        };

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
        IValidator<CreateScheduleInput>? createValidator = null,
        IValidator<UpdatePatternInput>? updatePatternValidator = null,
        IValidator<ConvertToRecurringInput>? convertValidator = null) =>
        new(
            scheduleRepository ?? Mock.Of<IScheduleRepository>(),
            classes,
            users,
            unitOfWork ?? Mock.Of<IUnitOfWork>(),
            updateValidator ?? new UpdateSessionInputValidator(),
            updatePatternValidator ?? new UpdatePatternInputValidator(),
            convertValidator ?? new ConvertToRecurringInputValidator(),
            currentUser,
            createValidator ?? new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance);
}

