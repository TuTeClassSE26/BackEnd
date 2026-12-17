using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Time;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Materials;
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
            .WithMessage("Mã lớp học không được để trống.");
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
            .WithMessage("Bạn không có quyền truy cập vào lớp học này.");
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
        result.Assignments.Should().BeEmpty();
    }

    [Fact]
    public async Task GetSession_ReturnsOnlyPublishedAssignmentsForSessionOrderedByCreatedAtDesc()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var older = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            SessionId = session.SessionId,
            Title = "Older published",
            IsExam = true,
            AssignmentType = "Exam",
            Deadline = Utc(2026, 8, 20, 4, 0),
            DurationMinutes = 45,
            TotalScore = 10,
            Status = AssignmentStatuses.Published,
            CreatedAt = Utc(2026, 8, 1, 1, 0)
        };
        var newer = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            SessionId = session.SessionId,
            Title = "Newer published",
            IsExam = false,
            Status = AssignmentStatuses.Published,
            CreatedAt = Utc(2026, 8, 1, 2, 0)
        };

        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var assignments = new Mock<IAssignmentRepository>();
        assignments
            .Setup(x => x.GetPublishedAssignmentProgressBySessionAsync(session.ClassId, session.SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAssignmentProgressQueryResult(
                [newer, older],
                2,
                new Dictionary<Guid, int> { [newer.AssignmentId] = 1, [older.AssignmentId] = 2 }));

        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            assignmentRepository: assignments.Object);

        var result = await sut.GetSessionAsync(session.SessionId);

        result.Assignments.Should().HaveCount(2);
        result.Assignments[0].AssignmentId.Should().Be(newer.AssignmentId);
        result.Assignments[0].Title.Should().Be("Newer published");
        result.Assignments[1].AssignmentId.Should().Be(older.AssignmentId);
        result.Assignments[1].IsExam.Should().BeTrue();
        result.Assignments[1].AssignmentType.Should().Be("Exam");
        result.Assignments[1].DurationMinutes.Should().Be(45);
        result.Assignments[1].Status.Should().Be(AssignmentStatuses.Published);
        result.Assignments[0].SubmittedCount.Should().Be(1);
        result.Assignments[0].TotalStudentCount.Should().Be(2);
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
        var assignment = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = session.ClassId,
            SessionId = session.SessionId,
            Title = "Published assignment",
            Status = AssignmentStatuses.Published,
        };
        var assignments = new Mock<IAssignmentRepository>();
        assignments
            .Setup(x => x.GetPublishedAssignmentProgressBySessionAsync(session.ClassId, session.SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAssignmentProgressQueryResult(
                [assignment],
                20,
                new Dictionary<Guid, int> { [assignment.AssignmentId] = 3 }));
        var sut = CreateSut(
            classes.Object,
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            assignmentRepository: assignments.Object);

        var result = await sut.GetSessionAsync(session.SessionId);

        result.Lesson.Should().BeNull();
        result.Assignments.Should().ContainSingle();
        result.Assignments[0].SubmittedCount.Should().BeNull();
        result.Assignments[0].TotalStudentCount.Should().BeNull();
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
        var unitOfWork = CreateTransactionalUnitOfWork();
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

    [Fact]
    public async Task UpdateSession_TimeAndLocationChange_EnqueuesConcreteSummary()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Location = "Phòng cũ";
        var start = Utc(2026, 8, 21, 2, 0);
        var outbox = new Mock<INotificationOutboxWriter>();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            notificationOutboxWriter: outbox.Object);

        await sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start.AddMinutes(90), "Phòng B101", null));

        outbox.Verify(
            x => x.EnqueueAsync(
                It.Is<NotificationOutboxEnqueueCommand>(command =>
                    command.Title == "Lịch học đã thay đổi" &&
                    command.Summary == "Buổi học lớp Math 9A chuyển sang 09:00–10:30 Thứ 6 21/08/2026, địa điểm: Phòng B101."),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("Draft")]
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
    public async Task UpdateSession_SelectedCompleted_ThrowsSequenceLocked()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = SessionStatus.Completed.ToString();
        var (sut, _) = CreateUpdateSut(userId, session);
        var start = Utc(2026, 8, 20, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(start, start.AddMinutes(90), null, null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.SequenceLocked");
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
        var originalStart = session.StartDateTime;
        var (sut, schedules) = CreateUpdateSut(userId, session);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                session.Class.TeacherId,
                It.IsAny<IReadOnlyCollection<Guid>>(),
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
        session.StartDateTime.Should().Be(originalStart);
        session.Location.Should().BeNull();
    }

    [Fact]
    public async Task UpdateSession_TransactionConflict_ReturnsOverlap()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(x => x.ExecuteInTransactionAsync(
                It.IsAny<Func<CancellationToken, Task>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TransactionConflictException("conflict", new InvalidOperationException()));
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            Mock.Of<IScheduleRepository>(),
            unitOfWork.Object);

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(session.StartDateTime, session.EndDateTime, null, null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.Overlap");
    }

    [Fact]
    public async Task UpdateSession_AtElevenPmVietnam_TargetSevenAmSameDay_RejectsWithoutSaving()
    {
        var now = Utc(2026, 8, 24, 16, 0);
        var session = CreateSession();
        session.StartDateTime = Utc(2026, 8, 25, 1, 0);
        session.EndDateTime = session.StartDateTime.AddMinutes(90);
        var userId = Guid.NewGuid();
        var unitOfWork = CreateTransactionalUnitOfWork();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));
        var target = Utc(2026, 8, 24, 0, 0); // 07:00 Vietnam on the same civil day.

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(target, target.AddMinutes(90), "Room B", null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.PastCannotBeScheduled");
        session.StartDateTime.Should().Be(Utc(2026, 8, 25, 1, 0));
        session.Location.Should().BeNull();
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSession_UnchangedPastStartMetadataOnly_Rejects()
    {
        var now = Utc(2026, 8, 24, 16, 0);
        var session = CreateSession();
        session.StartDateTime = now.AddHours(-2);
        session.EndDateTime = now.AddHours(-1);
        var originalStart = session.StartDateTime;
        var userId = Guid.NewGuid();
        var unitOfWork = CreateTransactionalUnitOfWork();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(session.StartDateTime, session.EndDateTime, "New room", null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.PastCannotBeScheduled");
        session.StartDateTime.Should().Be(originalStart);
        session.Location.Should().BeNull();
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSession_TargetExactlyNowRejects_ButOneTickLaterSucceeds()
    {
        var now = Utc(2026, 8, 24, 16, 0);
        var session = CreateSession();
        session.StartDateTime = now.AddHours(2);
        session.EndDateTime = session.StartDateTime.AddMinutes(90);
        var userId = Guid.NewGuid();
        var unitOfWork = CreateTransactionalUnitOfWork();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var atBoundary = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(now, now.AddMinutes(90), null, null));
        await atBoundary.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.PastCannotBeScheduled");

        var futureStart = now.AddTicks(1);
        var result = await sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(futureStart, futureStart.AddMinutes(90), null, null));

        result.StartDateTime.Should().Be(futureStart);
        unitOfWork.Verify(x => x.ExecuteInTransactionAsync(
            It.IsAny<Func<CancellationToken, Task>>(),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateSession_StartedScheduledSessionMovedToFuture_ThrowsSequenceLocked()
    {
        var now = Utc(2026, 8, 24, 16, 0);
        var session = CreateSession();
        session.StartDateTime = now.AddMinutes(-15);
        session.EndDateTime = now.AddMinutes(75);
        var originalStart = session.StartDateTime;
        var userId = Guid.NewGuid();
        var unitOfWork = CreateTransactionalUnitOfWork();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        schedules.Setup(x => x.GetActiveSessionsInClassRangeAsync(
                session.ClassId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var target = now.AddDays(1);
        var act = () => sut.UpdateSessionAsync(
            session.SessionId,
            new UpdateSessionInput(target, target.AddMinutes(90), null, null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.SequenceLocked");
        session.StartDateTime.Should().Be(originalStart);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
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
    public async Task UpdateSession_MoveForward_ReassignsSlotsAndPreservesSessionIdentity()
    {
        var userId = Guid.NewGuid();
        var first = CreateSession();
        first.StartDateTime = Utc(2026, 8, 21, 1, 0);
        first.EndDateTime = Utc(2026, 8, 21, 2, 30);
        first.Location = "Room A";
        first.Lesson = new Lesson { LessonId = Guid.NewGuid(), SessionId = first.SessionId, Title = "Buổi 1" };
        var second = CreateSession();
        second.ClassId = first.ClassId;
        second.Class = first.Class;
        second.StartDateTime = Utc(2026, 8, 22, 1, 0);
        second.EndDateTime = Utc(2026, 8, 22, 2, 30);
        second.Location = "Room B";
        second.Lesson = new Lesson { LessonId = Guid.NewGuid(), SessionId = second.SessionId, Title = "Buổi 2" };
        var third = CreateSession();
        third.ClassId = first.ClassId;
        third.Class = first.Class;
        third.StartDateTime = Utc(2026, 8, 23, 1, 0);
        third.EndDateTime = Utc(2026, 8, 23, 2, 30);
        third.Location = "Room C";
        third.Lesson = new Lesson { LessonId = Guid.NewGuid(), SessionId = third.SessionId, Title = "Buổi 3" };
        var firstSessionId = first.SessionId;
        var firstLessonId = first.Lesson.LessonId;
        var secondSessionId = second.SessionId;
        var secondLessonId = second.Lesson.LessonId;
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(first.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(first);
        schedules.Setup(x => x.GetActiveSessionsInClassRangeAsync(
                first.ClassId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([first, second, third]);
        var unitOfWork = CreateTransactionalUnitOfWork();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, first.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);
        var requestedStart = Utc(2026, 8, 24, 1, 0);

        await sut.UpdateSessionAsync(
            first.SessionId,
            new UpdateSessionInput(requestedStart, requestedStart.AddMinutes(90), " New room ", null));

        first.SessionId.Should().Be(firstSessionId);
        first.Lesson!.LessonId.Should().Be(firstLessonId);
        first.StartDateTime.Should().Be(Utc(2026, 8, 22, 1, 0));
        first.Location.Should().Be("New room");
        second.SessionId.Should().Be(secondSessionId);
        second.Lesson!.LessonId.Should().Be(secondLessonId);
        second.StartDateTime.Should().Be(Utc(2026, 8, 23, 1, 0));
        second.Location.Should().Be("Room B");
        third.StartDateTime.Should().Be(requestedStart);
        third.Location.Should().Be("Room C");
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateSession_RangeContainsCompleted_ThrowsSequenceLockedWithoutSaving()
    {
        var userId = Guid.NewGuid();
        var selected = CreateSession();
        selected.StartDateTime = Utc(2026, 8, 21, 1, 0);
        selected.EndDateTime = Utc(2026, 8, 21, 2, 30);
        var locked = CreateSession();
        locked.ClassId = selected.ClassId;
        locked.Class = selected.Class;
        locked.StartDateTime = Utc(2026, 8, 22, 1, 0);
        locked.EndDateTime = Utc(2026, 8, 22, 2, 30);
        locked.Status = SessionStatus.Completed.ToString();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(selected.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(selected);
        schedules.Setup(x => x.GetActiveSessionsInClassRangeAsync(
                selected.ClassId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([selected, locked]);
        var unitOfWork = CreateTransactionalUnitOfWork();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, selected.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);
        var requestedStart = Utc(2026, 8, 23, 1, 0);

        var act = () => sut.UpdateSessionAsync(
            selected.SessionId,
            new UpdateSessionInput(requestedStart, requestedStart.AddMinutes(90), null, null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.SequenceLocked");
        selected.StartDateTime.Should().Be(Utc(2026, 8, 21, 1, 0));
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSession_MoveBackward_PreservesContentOrder()
    {
        var userId = Guid.NewGuid();
        var first = CreateSession();
        first.StartDateTime = Utc(2026, 8, 21, 1, 0);
        first.EndDateTime = Utc(2026, 8, 21, 2, 30);
        first.Lesson = new Lesson { Title = "Buổi 1" };
        var second = CreateSession();
        second.ClassId = first.ClassId;
        second.Class = first.Class;
        second.StartDateTime = Utc(2026, 8, 22, 1, 0);
        second.EndDateTime = Utc(2026, 8, 22, 2, 30);
        second.Lesson = new Lesson { Title = "Buổi 2" };
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(second.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(second);
        schedules.Setup(x => x.GetActiveSessionsInClassRangeAsync(
                first.ClassId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([first, second]);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, first.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);
        var requestedStart = Utc(2026, 8, 20, 1, 0);

        await sut.UpdateSessionAsync(
            second.SessionId,
            new UpdateSessionInput(requestedStart, requestedStart.AddMinutes(90), null, null));

        first.Lesson!.Title.Should().Be("Buổi 1");
        first.StartDateTime.Should().Be(requestedStart);
        second.Lesson!.Title.Should().Be("Buổi 2");
        second.StartDateTime.Should().Be(Utc(2026, 8, 21, 1, 0));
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
        pattern.EndDate.Should().Be(new DateTime(2026, 8, 26, 0, 0, 0, DateTimeKind.Utc));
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
        pattern.EndDate.Should().Be(pattern.StartDate);
        pattern.EndDate!.Value.Kind.Should().Be(DateTimeKind.Utc);
        created.StartDate.Kind.Should().Be(DateTimeKind.Utc);
        pattern.DaysOfWeek.Should().Be("Monday,Wednesday");
        monday.Status.Should().Be(SessionStatus.Scheduled.ToString());
        monday.IsDeleted.Should().BeFalse();
        completed.Status.Should().Be(SessionStatus.Completed.ToString());
        schedules.Verify(x => x.AddSessions(It.Is<IEnumerable<ClassSession>>(items => items.Count() == 1)), Times.Once);
    }

    [Fact]
    public async Task UpdatePattern_ChangeWeekdays_MovesScheduledSessionWithLearningDataInPlace()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var session = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var lessonId = session.Lesson!.LessonId = Guid.NewGuid();
        session.Lesson.Title = "Nội dung đã soạn";
        session.Lesson.LearningMaterials.Add(new LearningMaterial
        {
            MaterialId = Guid.NewGuid(),
            LessonId = lessonId,
            Title = "Tài liệu"
        });
        var originalSessionId = session.SessionId;
        var (sut, schedules, _) = CreatePatternSut(userId, pattern, [session]);
        SchedulePattern? createdPattern = null;
        schedules.Setup(x => x.AddPattern(It.IsAny<SchedulePattern>()))
            .Callback<SchedulePattern>(created => createdPattern = created);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            new UpdatePatternInput(
                [DayOfWeek.Tuesday],
                "08:00",
                "09:30",
                "Occurrences",
                pattern.Occurrences,
                null,
                "Phòng mới",
                null,
                pattern.StartDate,
                null));

        createdPattern.Should().NotBeNull();
        result.CreatedCount.Should().Be(0);
        result.DeletedCount.Should().Be(0);
        result.UpdatedCount.Should().Be(1);
        session.SessionId.Should().Be(originalSessionId);
        session.PatternId.Should().Be(createdPattern!.PatternId);
        session.Lesson.LessonId.Should().Be(lessonId);
        session.Lesson.LearningMaterials.Should().ContainSingle();
        session.IsDeleted.Should().BeFalse();
        schedules.Verify(x => x.AddSessions(It.IsAny<IEnumerable<ClassSession>>()), Times.Never);
    }

    [Fact]
    public async Task UpdatePattern_ReplaceOneWeekday_KeepsTheOtherWeekdaysOnTheCalendar()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        pattern.DaysOfWeek = "Monday,Wednesday,Friday";
        pattern.StartDate = new DateTime(2026, 8, 24);
        pattern.Occurrences = 6;
        var dates = new[]
        {
            new DateTime(2026, 8, 24),
            new DateTime(2026, 8, 26),
            new DateTime(2026, 8, 28),
            new DateTime(2026, 8, 31),
            new DateTime(2026, 9, 2),
            new DateTime(2026, 9, 4)
        };
        var sessions = dates
            .Select(date => CreatePatternSession(pattern, date, SessionStatus.Scheduled))
            .ToList();
        var (sut, _, _) = CreatePatternSut(userId, pattern, sessions);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            new UpdatePatternInput(
                [DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Friday],
                "08:00",
                "09:30",
                "Occurrences",
                6,
                null,
                "Phòng 202",
                null,
                new DateTime(2026, 8, 24),
                pattern.StartDate));

        result.DeletedCount.Should().Be(0);
        result.CreatedCount.Should().Be(0);
        sessions.Should().OnlyContain(session => !session.IsDeleted);
        sessions.Select(session => VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date)
            .Should().Equal(
                new DateTime(2026, 8, 25),
                new DateTime(2026, 8, 26),
                new DateTime(2026, 8, 28),
                new DateTime(2026, 9, 1),
                new DateTime(2026, 9, 2),
                new DateTime(2026, 9, 4));
    }

    [Fact]
    public async Task UpdatePattern_ChangeWeekdayBackward_MovesSessionToEarlierDayInSameWeek()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        pattern.DaysOfWeek = "Wednesday";
        pattern.StartDate = new DateTime(2026, 9, 30);
        pattern.Occurrences = 3;
        var sessions = Enumerable.Range(0, 3)
            .Select(index => CreatePatternSession(
                pattern,
                pattern.StartDate.AddDays(index * 7),
                SessionStatus.Scheduled))
            .ToList();
        var originalIds = sessions.Select(session => session.SessionId).ToList();
        var (sut, schedules, _) = CreatePatternSut(userId, pattern, sessions);
        SchedulePattern? createdPattern = null;
        schedules.Setup(x => x.AddPattern(It.IsAny<SchedulePattern>()))
            .Callback<SchedulePattern>(created => createdPattern = created);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            SingleDayInput(
                DayOfWeek.Tuesday,
                pattern.StartDate,
                pattern.StartDate,
                occurrences: 3));

        result.UpdatedCount.Should().Be(3);
        result.CreatedCount.Should().Be(0);
        result.DeletedCount.Should().Be(0);
        sessions.Select(session => session.SessionId).Should().Equal(originalIds);
        sessions.Select(session => VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date)
            .Should().Equal(
                new DateTime(2026, 9, 29),
                new DateTime(2026, 10, 6),
                new DateTime(2026, 10, 13));
        createdPattern.Should().NotBeNull();
        createdPattern!.StartDate.Should().Be(new DateTime(2026, 9, 29, 0, 0, 0, DateTimeKind.Utc));
        sessions.Should().OnlyContain(session => session.PatternId == createdPattern.PatternId);
    }

    [Fact]
    public async Task UpdatePattern_ChangeWeekdayBackward_UsesVietnamDateNearUtcMidnight()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        pattern.DaysOfWeek = "Wednesday";
        pattern.StartTime = "01:00";
        pattern.EndTime = "02:30";
        pattern.StartDate = new DateTime(2026, 9, 30);
        pattern.Occurrences = 1;
        var session = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        session.StartDateTime = Utc(2026, 9, 29, 18, 0); // 01:00 Wednesday in Vietnam
        session.EndDateTime = Utc(2026, 9, 29, 19, 30);
        var (sut, _, _) = CreatePatternSut(userId, pattern, [session]);

        await sut.UpdatePatternAsync(
            pattern.PatternId,
            new UpdatePatternInput(
                [DayOfWeek.Tuesday],
                "01:00",
                "02:30",
                "Occurrences",
                1,
                null,
                null,
                null,
                new DateTime(2026, 9, 30),
                pattern.StartDate));

        session.StartDateTime.Should().Be(Utc(2026, 9, 28, 18, 0));
        VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date
            .Should().Be(new DateTime(2026, 9, 29));
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, 28)]
    [InlineData(DayOfWeek.Tuesday, 29)]
    [InlineData(DayOfWeek.Thursday, 1)]
    [InlineData(DayOfWeek.Friday, 2)]
    [InlineData(DayOfWeek.Saturday, 3)]
    [InlineData(DayOfWeek.Sunday, 4)]
    public async Task UpdatePattern_ChangeWeekday_TargetsEveryDayInSameMondayToSundayWeek(
        DayOfWeek targetDay,
        int expectedDayOfMonth)
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        pattern.DaysOfWeek = "Wednesday";
        pattern.StartDate = new DateTime(2026, 9, 30);
        pattern.Occurrences = 1;
        var session = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var (sut, _, _) = CreatePatternSut(userId, pattern, [session]);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            SingleDayInput(targetDay, pattern.StartDate, pattern.StartDate, occurrences: 1));

        var expectedMonth = expectedDayOfMonth >= 28 ? 9 : 10;
        VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date
            .Should().Be(new DateTime(2026, expectedMonth, expectedDayOfMonth));
        result.CreatedCount.Should().Be(0);
        result.DeletedCount.Should().Be(0);
    }

    [Fact]
    public async Task UpdatePattern_ChangeWeekday_DoesNotMoveTargetBeforeKeptSessionInSameWeek()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        pattern.DaysOfWeek = "Tuesday,Wednesday";
        pattern.StartDate = new DateTime(2026, 9, 29);
        pattern.Occurrences = 2;
        var kept = CreatePatternSession(pattern, new DateTime(2026, 9, 29), SessionStatus.Scheduled);
        var movable = CreatePatternSession(pattern, new DateTime(2026, 9, 30), SessionStatus.Scheduled);
        var keptStart = kept.StartDateTime;
        var (sut, _, _) = CreatePatternSut(userId, pattern, [kept, movable]);

        await sut.UpdatePatternAsync(
            pattern.PatternId,
            SingleDayInput(
                DayOfWeek.Monday,
                pattern.StartDate,
                new DateTime(2026, 9, 30),
                occurrences: 2));

        kept.StartDateTime.Should().Be(keptStart);
        VietnamDateTime.ToLocalDateTime(movable.StartDateTime).Date
            .Should().Be(new DateTime(2026, 10, 5));
    }

    [Fact]
    public async Task UpdatePattern_ChangeWeekdayRoundTrip_RestoresOriginalWeeksAndIdentity()
    {
        var userId = Guid.NewGuid();
        var originalPattern = CreatePattern();
        originalPattern.DaysOfWeek = "Tuesday";
        originalPattern.StartDate = new DateTime(2026, 9, 29);
        originalPattern.Occurrences = 3;
        var sessions = Enumerable.Range(0, 3)
            .Select(index => CreatePatternSession(
                originalPattern,
                originalPattern.StartDate.AddDays(index * 7),
                SessionStatus.Scheduled))
            .ToList();
        var originalIds = sessions.Select(session => session.SessionId).ToList();
        var originalLessons = sessions.Select(session => session.Lesson).ToList();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetPatternWithClassAsync(
                originalPattern.PatternId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(originalPattern);
        schedules.Setup(x => x.GetSessionsByPatternIdAsync(
                originalPattern.PatternId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(sessions);
        var createdPatterns = new List<SchedulePattern>();
        schedules.Setup(x => x.AddPattern(It.IsAny<SchedulePattern>()))
            .Callback<SchedulePattern>(created => createdPatterns.Add(created));
        var unitOfWork = CreateTransactionalUnitOfWork();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, originalPattern.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);

        var forwardResult = await sut.UpdatePatternAsync(
            originalPattern.PatternId,
            SingleDayInput(
                DayOfWeek.Wednesday,
                originalPattern.StartDate,
                originalPattern.StartDate,
                occurrences: 3));
        var wednesdayPattern = createdPatterns.Should().ContainSingle().Subject;
        wednesdayPattern.Class = originalPattern.Class;
        schedules.Setup(x => x.GetPatternWithClassAsync(
                wednesdayPattern.PatternId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(wednesdayPattern);
        schedules.Setup(x => x.GetSessionsByPatternIdAsync(
                wednesdayPattern.PatternId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(sessions);

        var backwardResult = await sut.UpdatePatternAsync(
            wednesdayPattern.PatternId,
            SingleDayInput(
                DayOfWeek.Tuesday,
                wednesdayPattern.StartDate,
                new DateTime(2026, 9, 30),
                occurrences: 3));

        forwardResult.CreatedCount.Should().Be(0);
        forwardResult.DeletedCount.Should().Be(0);
        backwardResult.CreatedCount.Should().Be(0);
        backwardResult.DeletedCount.Should().Be(0);
        sessions.Select(session => session.SessionId).Should().Equal(originalIds);
        sessions.Select(session => session.Lesson).Should().Equal(originalLessons);
        sessions.Select(session => VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date)
            .Should().Equal(
                new DateTime(2026, 9, 29),
                new DateTime(2026, 10, 6),
                new DateTime(2026, 10, 13));
        sessions.Should().OnlyContain(session => !session.IsDeleted);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task UpdatePattern_ReduceOccurrences_SoftDeletesSurplusAndKeepsLearningData()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        pattern.Occurrences = 3;
        var first = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var second = CreatePatternSession(pattern, pattern.StartDate.AddDays(2), SessionStatus.Scheduled);
        var third = CreatePatternSession(pattern, pattern.StartDate.AddDays(7), SessionStatus.Scheduled);
        third.Lesson!.Title = "Không được mất";
        var lesson = third.Lesson;
        var (sut, _, unitOfWork) = CreatePatternSut(userId, pattern, [first, second, third]);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            new UpdatePatternInput(
                [DayOfWeek.Monday, DayOfWeek.Wednesday],
                "08:00",
                "09:30",
                "Occurrences",
                1,
                null,
                null,
                null,
                pattern.StartDate,
                null));

        result.CreatedCount.Should().Be(0);
        result.DeletedCount.Should().Be(2);
        first.IsDeleted.Should().BeFalse();
        second.IsDeleted.Should().BeTrue();
        third.IsDeleted.Should().BeTrue();
        third.Lesson.Should().BeSameAs(lesson);
        third.Lesson!.Title.Should().Be("Không được mất");
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(SessionStatus.Completed)]
    [InlineData(SessionStatus.Cancelled)]
    public async Task UpdatePattern_FutureLockedSession_ReservesItsSlot(SessionStatus lockedStatus)
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var completed = CreatePatternSession(pattern, pattern.StartDate, lockedStatus);
        var scheduled = CreatePatternSession(pattern, pattern.StartDate.AddDays(2), SessionStatus.Scheduled);
        completed.StartDateTime = Utc(2026, 8, 24, 1, 0);
        completed.EndDateTime = Utc(2026, 8, 24, 2, 30);
        scheduled.StartDateTime = Utc(2026, 8, 26, 1, 0);
        scheduled.EndDateTime = Utc(2026, 8, 26, 2, 30);
        var originalScheduledStart = scheduled.StartDateTime;
        var (sut, _, _) = CreatePatternSut(userId, pattern, [completed, scheduled]);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            SameDowInput(pattern.StartDate));

        result.KeptCount.Should().Be(1);
        result.UpdatedCount.Should().Be(0);
        result.CreatedCount.Should().Be(0);
        result.DeletedCount.Should().Be(0);
        completed.Status.Should().Be(lockedStatus.ToString());
        scheduled.StartDateTime.Should().Be(originalScheduledStart);
    }

    [Fact]
    public async Task UpdatePattern_EffectiveDate_UsesVietnamCivilDate()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        pattern.DaysOfWeek = "Saturday";
        pattern.StartTime = "01:00";
        pattern.EndTime = "02:30";
        pattern.StartDate = new DateTime(2026, 8, 22);
        pattern.Occurrences = 1;
        var session = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        session.StartDateTime = Utc(2026, 8, 21, 18, 0); // 01:00 ngày 22/08 tại Việt Nam
        session.EndDateTime = Utc(2026, 8, 21, 19, 30);
        var (sut, _, _) = CreatePatternSut(userId, pattern, [session]);

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            new UpdatePatternInput(
                [DayOfWeek.Saturday],
                "01:00",
                "02:30",
                "Occurrences",
                1,
                null,
                null,
                null,
                new DateTime(2026, 8, 22),
                null));

        result.KeptCount.Should().Be(0);
        result.DeletedCount.Should().Be(0);
        session.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task UpdatePattern_Overlap_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var monday = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var originalSessionStart = monday.StartDateTime;
        var originalPatternStartTime = pattern.StartTime;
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
        monday.StartDateTime.Should().Be(originalSessionStart);
        pattern.StartTime.Should().Be(originalPatternStartTime);
    }

    [Theory]
    [InlineData("08:00", "09:30")]
    [InlineData("23:00", "23:30")]
    public async Task UpdatePattern_GeneratedOccurrenceAtOrBeforeNow_RejectsWholeRequest(
        string startTime,
        string endTime)
    {
        var now = Utc(2026, 8, 24, 16, 0); // 23:00 Vietnam.
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var session = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var originalStart = session.StartDateTime;
        var originalPatternStartTime = pattern.StartTime;
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetPatternWithClassAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pattern);
        schedules.Setup(x => x.GetSessionsByPatternIdAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([session]);
        var unitOfWork = CreateTransactionalUnitOfWork();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, pattern.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var act = () => sut.UpdatePatternAsync(
            pattern.PatternId,
            SameDowInput(pattern.StartDate, startTime, endTime));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.PastCannotBeScheduled");
        session.StartDateTime.Should().Be(originalStart);
        session.IsDeleted.Should().BeFalse();
        pattern.StartTime.Should().Be(originalPatternStartTime);
        schedules.Verify(x => x.AddSessions(It.IsAny<IEnumerable<ClassSession>>()), Times.Never);
        schedules.Verify(x => x.AddPattern(It.IsAny<SchedulePattern>()), Times.Never);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSession_RangeContainsCancelled_IgnoresCancelledAndMovesSelected()
    {
        var userId = Guid.NewGuid();
        var selected = CreateSession();
        selected.StartDateTime = Utc(2026, 8, 21, 1, 0);
        selected.EndDateTime = Utc(2026, 8, 21, 2, 30);
        var cancelled = CreateSession();
        cancelled.ClassId = selected.ClassId;
        cancelled.Class = selected.Class;
        cancelled.StartDateTime = Utc(2026, 8, 22, 1, 0);
        cancelled.EndDateTime = Utc(2026, 8, 22, 2, 30);
        cancelled.Status = SessionStatus.Cancelled.ToString();
        cancelled.CancellationReason = "Giáo viên bận";
        var originalCancelledStart = cancelled.StartDateTime;
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(selected.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(selected);
        schedules.Setup(x => x.GetActiveSessionsInClassRangeAsync(
                selected.ClassId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([selected, cancelled]);
        var unitOfWork = CreateTransactionalUnitOfWork();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, selected.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);
        var requestedStart = Utc(2026, 8, 23, 1, 0);

        await sut.UpdateSessionAsync(
            selected.SessionId,
            new UpdateSessionInput(requestedStart, requestedStart.AddMinutes(90), null, null));

        selected.StartDateTime.Should().Be(requestedStart);
        cancelled.StartDateTime.Should().Be(originalCancelledStart);
        cancelled.Status.Should().Be(SessionStatus.Cancelled.ToString());
        cancelled.CancellationReason.Should().Be("Giáo viên bận");
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdatePattern_KeepsStartedCompletedAndCancelledSessions()
    {
        var now = Utc(2026, 8, 24, 9, 0);
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var started = CreatePatternSession(pattern, pattern.StartDate, SessionStatus.Scheduled);
        var completed = CreatePatternSession(pattern, pattern.StartDate.AddDays(2), SessionStatus.Completed);
        var cancelled = CreatePatternSession(pattern, pattern.StartDate.AddDays(7), SessionStatus.Cancelled);
        var movable = CreatePatternSession(pattern, pattern.StartDate.AddDays(9), SessionStatus.Scheduled);
        started.Location = "Started room";
        completed.Location = "Completed room";
        cancelled.Location = "Cancelled room";
        cancelled.CancellationReason = "Teacher unavailable";
        started.Lesson!.Title = "Started lesson";
        completed.Lesson!.Title = "Completed lesson";
        cancelled.Lesson!.Title = "Cancelled lesson";
        var lockedSnapshots = new[] { started, completed, cancelled }
            .ToDictionary(
                session => session.SessionId,
                session => (session.StartDateTime, session.EndDateTime, session.PatternId, session.Location, session.Lesson, session.CancellationReason));
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetPatternWithClassAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pattern);
        schedules.Setup(x => x.GetSessionsByPatternIdAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([started, completed, cancelled, movable]);
        var unitOfWork = CreateTransactionalUnitOfWork();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, pattern.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var result = await sut.UpdatePatternAsync(
            pattern.PatternId,
            SameDowInput(pattern.StartDate, startTime: "18:00", endTime: "19:30"));

        result.KeptCount.Should().Be(3);
        result.UpdatedCount.Should().Be(1);
        foreach (var locked in new[] { started, completed, cancelled })
        {
            var snapshot = lockedSnapshots[locked.SessionId];
            (locked.StartDateTime, locked.EndDateTime, locked.PatternId, locked.Location, locked.Lesson, locked.CancellationReason)
                .Should().Be(snapshot);
        }

        movable.StartDateTime.Should().BeAfter(now);
        unitOfWork.Verify(x => x.ExecuteInTransactionAsync(
            It.IsAny<Func<CancellationToken, Task>>(),
            It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdatePattern_TransactionConflict_ReturnsOverlap()
    {
        var userId = Guid.NewGuid();
        var pattern = CreatePattern();
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(x => x.ExecuteInTransactionAsync(
                It.IsAny<Func<CancellationToken, Task>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TransactionConflictException("conflict", new InvalidOperationException()));
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, pattern.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            Mock.Of<IScheduleRepository>(),
            unitOfWork.Object);

        var act = () => sut.UpdatePatternAsync(pattern.PatternId, SameDowInput(pattern.StartDate));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.Overlap");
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

    [Theory]
    [InlineData(SessionStatus.Completed)]
    [InlineData(SessionStatus.Cancelled)]
    public async Task ConvertToRecurring_NonScheduledStatus_ThrowsBadRequest(SessionStatus status)
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = status.ToString();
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

    [Fact]
    public async Task ConvertToRecurring_SourceWeekdayNotSelected_MovesSourceToFirstOccurrence()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.PatternId = null;
        session.StartDateTime = Utc(2026, 8, 25, 4, 0); // Tuesday 11:00 VN
        session.EndDateTime = Utc(2026, 8, 25, 5, 30);
        var (sut, createdSessions) = CreateConvertSut(userId, session);

        var result = await sut.ConvertToRecurringAsync(
            session.SessionId,
            new ConvertToRecurringInput(
                [DayOfWeek.Wednesday],
                "11:00",
                "12:30",
                new DateTime(2026, 8, 25),
                "Occurrences",
                2,
                null,
                "Phòng A",
                null));

        session.StartDateTime.Should().Be(Utc(2026, 8, 26, 4, 0)); // Wednesday 11:00 VN
        session.EndDateTime.Should().Be(Utc(2026, 8, 26, 5, 30));
        createdSessions().Should().ContainSingle()
            .Which.StartDateTime.Should().Be(Utc(2026, 9, 2, 4, 0));
        result.GeneratedSessionsCount.Should().Be(2);
    }

    [Fact]
    public async Task ConvertToRecurring_EarlyMorningVnSession_MatchesSourceDayByLocalDate()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.PatternId = null;
        session.StartDateTime = Utc(2026, 8, 24, 23, 30); // Tuesday 25/08 06:30 VN
        session.EndDateTime = Utc(2026, 8, 25, 1, 0);
        var (sut, createdSessions) = CreateConvertSut(userId, session);

        var result = await sut.ConvertToRecurringAsync(
            session.SessionId,
            new ConvertToRecurringInput(
                [DayOfWeek.Tuesday],
                "06:30",
                "08:00",
                new DateTime(2026, 8, 25),
                "Occurrences",
                3,
                null,
                null,
                null));

        session.StartDateTime.Should().Be(Utc(2026, 8, 24, 23, 30));
        createdSessions().Select(s => s.StartDateTime).Should().Equal(
            Utc(2026, 8, 31, 23, 30),
            Utc(2026, 9, 7, 23, 30));
        result.GeneratedSessionsCount.Should().Be(3);
    }

    private (ScheduleService Sut, Func<IReadOnlyList<ClassSession>> CreatedSessions) CreateConvertSut(
        Guid userId,
        ClassSession session)
    {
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
        List<ClassSession> created = [];
        schedules.Setup(x => x.AddSessions(It.IsAny<IEnumerable<ClassSession>>()))
            .Callback<IEnumerable<ClassSession>>(items => created = items.ToList());
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            new Mock<IUnitOfWork>().Object);
        return (sut, () => created);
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
        var unitOfWork = CreateTransactionalUnitOfWork();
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

    private static UpdatePatternInput SingleDayInput(
        DayOfWeek dayOfWeek,
        DateTime startDate,
        DateTime effectiveFrom,
        int occurrences)
        => new(
            [dayOfWeek],
            "08:00",
            "09:30",
            "Occurrences",
            occurrences,
            null,
            "Phòng 202",
            null,
            effectiveFrom,
            startDate);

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

    #region DeleteSession tests

    [Fact]
    public async Task DeleteSession_EmptySessionId_ThrowsBadRequest()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object);

        var act = () => sut.DeleteSessionAsync(Guid.Empty);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Mã buổi học không được để trống.");
    }

    [Fact]
    public async Task DeleteSession_SessionNotFound_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var user = CreateTeacherUser(userId, teacherId);
        var users = CreateUserRepository(user);

        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object);

        var act = () => sut.DeleteSessionAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task DeleteSession_UserNotTeacherOwner_ThrowsForbiddenException()
    {
        var session = CreateSession();
        var userId = Guid.NewGuid();
        var differentTeacherId = Guid.NewGuid();
        var user = CreateTeacherUser(userId, differentTeacherId);
        var users = CreateUserRepository(user);

        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.DeleteSessionAsync(session.SessionId);

        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("Chỉ giáo viên sở hữu lớp học mới có quyền thực hiện thao tác trên buổi học.");
    }

    [Fact]
    public async Task DeleteSession_SessionCompleted_ThrowsBadRequestException()
    {
        var session = CreateSession();
        session.Status = SessionStatus.Completed.ToString();
        session.StartDateTime = DateTime.UtcNow.AddHours(2);
        session.EndDateTime = DateTime.UtcNow.AddHours(3);

        var userId = Guid.NewGuid();
        var teacherId = session.Class.TeacherId;
        var user = CreateTeacherUser(userId, teacherId);
        var users = CreateUserRepository(user);

        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.DeleteSessionAsync(session.SessionId);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Buổi học đã hoàn thành, không thể xóa.");
    }

    [Fact]
    public async Task DeleteSession_SessionPastEndTime_ThrowsBadRequestException()
    {
        var now = Utc(2026, 8, 24, 16, 0);
        var session = CreateSession();
        session.Status = SessionStatus.Scheduled.ToString();
        session.StartDateTime = now.AddHours(-2);
        session.EndDateTime = now.AddHours(-1);

        var userId = Guid.NewGuid();
        var teacherId = session.Class.TeacherId;
        var user = CreateTeacherUser(userId, teacherId);
        var users = CreateUserRepository(user);

        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var act = () => sut.DeleteSessionAsync(session.SessionId);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task DeleteSession_CancelledSession_ThrowsInvalidStatus()
    {
        var now = Utc(2026, 8, 20, 1, 30);
        var session = CreateSession();
        session.Status = SessionStatus.Cancelled.ToString();
        var userId = Guid.NewGuid();
        var users = CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId));
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var act = () => sut.DeleteSessionAsync(session.SessionId);

        await act.Should().ThrowAsync<BadRequestException>()
            .Where(exception => exception.Code == "Schedule.Session.InvalidStatus");
    }

    [Fact]
    public async Task DeleteSession_ValidFutureScheduledSession_SoftDeletesAndSaves()
    {
        var session = CreateSession();
        session.Status = SessionStatus.Scheduled.ToString();
        session.StartDateTime = DateTime.UtcNow.AddDays(1);
        session.EndDateTime = DateTime.UtcNow.AddDays(1).AddHours(2);

        var userId = Guid.NewGuid();
        var teacherId = session.Class.TeacherId;
        var user = CreateTeacherUser(userId, teacherId);
        var users = CreateUserRepository(user);

        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var unitOfWork = new Mock<IUnitOfWork>();

        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object);

        var result = await sut.DeleteSessionAsync(session.SessionId);

        result.Should().NotBeNull();
        result.SessionId.Should().Be(session.SessionId);
        result.Message.Should().Be("Xóa buổi học thành công.");
        session.IsDeleted.Should().BeTrue();
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static readonly DateTime DeleteScopeNow = Utc(2026, 8, 10, 0, 0);

    private sealed record DeleteScopeFixture(
        ScheduleService Sut,
        SchedulePattern Pattern,
        List<ClassSession> Sessions,
        Mock<IScheduleRepository> Schedules,
        Mock<INotificationOutboxWriter> Notifications,
        Mock<IUnitOfWork> UnitOfWork);

    /// <summary>
    /// Lịch lặp Thứ 2/4/6 có 5 buổi lúc 08:00 giờ VN: 03/08 (đã qua), 12/08, 14/08, 17/08, 19/08. Hôm nay là 10/08.
    /// Truyền <paramref name="days"/> để đổi các ngày (tháng 8/2026) có buổi học.
    /// </summary>
    private static DeleteScopeFixture CreateDeleteScopeFixture(
        string repeatEndType = nameof(RepeatEndType.None),
        IReadOnlyCollection<int>? sessionIndexesWithAssignments = null,
        int[]? days = null)
    {
        days ??= [3, 12, 14, 17, 19];
        var template = CreateSession();
        var pattern = new SchedulePattern
        {
            PatternId = Guid.NewGuid(),
            ClassId = template.ClassId,
            DaysOfWeek = "1,3,5",
            StartTime = "08:00",
            EndTime = "09:30",
            StartDate = Utc(2026, 8, 3, 0, 0),
            RepeatEndType = repeatEndType,
            Occurrences = repeatEndType == nameof(RepeatEndType.AfterOccurrences) ? days.Length : null,
            Class = template.Class
        };
        var sessions = days
            .Select(day => new ClassSession
            {
                SessionId = Guid.NewGuid(),
                ClassId = template.ClassId,
                PatternId = pattern.PatternId,
                Pattern = pattern,
                StartDateTime = Utc(2026, 8, day, 1, 0),
                EndDateTime = Utc(2026, 8, day, 2, 30),
                Status = SessionStatus.Scheduled.ToString(),
                Class = template.Class
            })
            .ToList();

        var userId = Guid.NewGuid();
        var users = CreateUserRepository(CreateTeacherUser(userId, template.Class.TeacherId));
        var schedules = new Mock<IScheduleRepository>();
        foreach (var session in sessions)
        {
            schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(session);
        }

        schedules.Setup(x => x.GetSessionsByPatternIdAsync(pattern.PatternId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => sessions.Where(session => !session.IsDeleted).ToList());
        var withAssignments = (sessionIndexesWithAssignments ?? [])
            .Select(index => sessions[index].SessionId)
            .ToList();
        schedules.Setup(x => x.GetSessionIdsWithAssignmentsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) => withAssignments.Where(id => ids.Contains(id)).ToList());

        var notifications = new Mock<INotificationOutboxWriter>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == DeleteScopeNow),
            notificationOutboxWriter: notifications.Object);

        return new DeleteScopeFixture(sut, pattern, sessions, schedules, notifications, unitOfWork);
    }

    [Fact]
    public async Task DeleteSession_FollowingScope_DeletesSelectedAndLaterSessionsAndEndsPattern()
    {
        var fixture = CreateDeleteScopeFixture();

        var result = await fixture.Sut.DeleteSessionAsync(fixture.Sessions[2].SessionId, DeleteSessionScope.Following);

        result.DeletedCount.Should().Be(3);
        result.KeptCount.Should().Be(0);
        result.Message.Should().Be("Đã xóa 3 buổi học.");
        fixture.Sessions.Select(session => session.IsDeleted).Should().Equal(false, false, true, true, true);
        fixture.Pattern.IsDeleted.Should().BeFalse();
        fixture.Pattern.EndDate.Should().Be(Utc(2026, 8, 12, 0, 0));
        fixture.Pattern.RepeatEndType.Should().Be(nameof(RepeatEndType.UntilDate));
        fixture.Notifications.Verify(x => x.EnqueueAsync(
                It.Is<NotificationOutboxEnqueueCommand>(command =>
                    command.Title == "Lịch học đã thay đổi" &&
                    command.Summary == "Lớp Math 9A đã hủy 3 buổi học từ 14/08/2026."),
                It.IsAny<CancellationToken>()),
            Times.Once);
        fixture.UnitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteSession_AllScope_KeepsPastAttendanceAndAssignmentSessions()
    {
        var fixture = CreateDeleteScopeFixture(
            nameof(RepeatEndType.AfterOccurrences),
            sessionIndexesWithAssignments: [3]);
        fixture.Sessions[1].Lesson = new Lesson { AttendanceOpenedAt = DeleteScopeNow };

        var result = await fixture.Sut.DeleteSessionAsync(fixture.Sessions[2].SessionId, DeleteSessionScope.All);

        result.DeletedCount.Should().Be(2);
        result.KeptCount.Should().Be(3);
        result.Message.Should().Be("Đã xóa 2 buổi học. Giữ lại 3 buổi đã diễn ra, đã điểm danh hoặc có bài tập.");
        fixture.Sessions.Select(session => session.IsDeleted).Should().Equal(false, false, true, false, true);
        fixture.Pattern.EndDate.Should().Be(Utc(2026, 8, 17, 0, 0));
        fixture.Pattern.Occurrences.Should().Be(3);
        fixture.Pattern.RepeatEndType.Should().Be(nameof(RepeatEndType.AfterOccurrences));
    }

    [Fact]
    public async Task DeleteSession_AllScope_NoSessionLeft_DeletesPattern()
    {
        var fixture = CreateDeleteScopeFixture();
        fixture.Sessions.RemoveAt(0);

        var result = await fixture.Sut.DeleteSessionAsync(fixture.Sessions[0].SessionId, DeleteSessionScope.All);

        result.DeletedCount.Should().Be(4);
        fixture.Sessions.Should().OnlyContain(session => session.IsDeleted);
        fixture.Pattern.IsDeleted.Should().BeTrue();
        fixture.Notifications.Verify(x => x.EnqueueAsync(
                It.Is<NotificationOutboxEnqueueCommand>(command =>
                    command.Summary == "Lớp Math 9A đã hủy 4 buổi học còn lại của lịch học định kỳ."),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeleteSession_FollowingScope_NothingDeletable_ThrowsNothingToDelete()
    {
        var fixture = CreateDeleteScopeFixture(sessionIndexesWithAssignments: [4]);

        var act = () => fixture.Sut.DeleteSessionAsync(fixture.Sessions[4].SessionId, DeleteSessionScope.Following);

        await act.Should().ThrowAsync<BadRequestException>()
            .Where(exception => exception.Code == "Schedule.Session.NothingToDelete");
        fixture.Sessions.Should().OnlyContain(session => !session.IsDeleted);
        fixture.UnitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteSession_SingleScope_OnlyDeletesSelectedSessionAndKeepsPattern()
    {
        var fixture = CreateDeleteScopeFixture();

        var result = await fixture.Sut.DeleteSessionAsync(fixture.Sessions[2].SessionId);

        result.DeletedCount.Should().Be(1);
        fixture.Sessions.Select(session => session.IsDeleted).Should().Equal(false, false, true, false, false);
        fixture.Pattern.EndDate.Should().BeNull();
        fixture.Pattern.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteSession_SingleScope_SessionWithAssignments_ThrowsHasAssignments()
    {
        var fixture = CreateDeleteScopeFixture(sessionIndexesWithAssignments: [2]);

        var act = () => fixture.Sut.DeleteSessionAsync(fixture.Sessions[2].SessionId);

        await act.Should().ThrowAsync<BadRequestException>()
            .Where(exception => exception.Code == "Schedule.Session.HasAssignments");
        fixture.Sessions[2].IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task PreviewDeleteSession_PatternSession_ReturnsCountsPerScope()
    {
        var fixture = CreateDeleteScopeFixture(sessionIndexesWithAssignments: [4]);

        var preview = await fixture.Sut.PreviewDeleteSessionAsync(fixture.Sessions[2].SessionId);

        preview.PatternId.Should().Be(fixture.Pattern.PatternId);
        preview.CanDeleteSingle.Should().BeTrue();
        preview.Following.Should().Be(new DeleteScopePreviewDto(2, 1));
        preview.All.Should().Be(new DeleteScopePreviewDto(3, 2));
        fixture.Sessions.Should().OnlyContain(session => !session.IsDeleted);
    }

    [Fact]
    public async Task PreviewDeleteSession_StandaloneSession_ReturnsOnlySingleScope()
    {
        var fixture = CreateDeleteScopeFixture();
        var session = fixture.Sessions[2];
        session.PatternId = null;
        session.Pattern = null;

        var preview = await fixture.Sut.PreviewDeleteSessionAsync(session.SessionId);

        preview.PatternId.Should().BeNull();
        preview.CanDeleteSingle.Should().BeTrue();
        preview.Following.Should().BeNull();
        preview.All.Should().BeNull();
    }

    /// <summary>Thứ 2 03/08 (đã qua), Thứ 4 12/08, Thứ 6 14/08, Thứ 2 17/08, Thứ 4 19/08, Thứ 6 21/08, Thứ 2 24/08, Thứ 4 26/08.</summary>
    private static readonly int[] SameWeekdayDays = [3, 12, 14, 17, 19, 21, 24, 26];

    [Fact]
    public async Task DeleteSession_SameWeekdayFollowingScope_DeletesOnlySameWeekdayAndRemovesDayFromPattern()
    {
        var fixture = CreateDeleteScopeFixture(nameof(RepeatEndType.AfterOccurrences), days: SameWeekdayDays);

        var result = await fixture.Sut.DeleteSessionAsync(
            fixture.Sessions[1].SessionId,
            DeleteSessionScope.SameWeekdayFollowing);

        result.DeletedCount.Should().Be(3);
        result.KeptCount.Should().Be(0);
        result.Message.Should().Be("Đã xóa 3 buổi học Thứ 4.");
        result.DeletedSessionIds.Should().Equal(
            fixture.Sessions[1].SessionId,
            fixture.Sessions[4].SessionId,
            fixture.Sessions[7].SessionId);
        fixture.Sessions.Select(session => session.IsDeleted)
            .Should().Equal(false, true, false, false, true, false, false, true);
        fixture.Pattern.IsDeleted.Should().BeFalse();
        fixture.Pattern.DaysOfWeek.Should().Be("Monday,Friday");
        fixture.Pattern.Occurrences.Should().Be(5);
        fixture.Pattern.RepeatEndType.Should().Be(nameof(RepeatEndType.AfterOccurrences));
        fixture.Pattern.EndDate.Should().BeNull();
        fixture.Notifications.Verify(x => x.EnqueueAsync(
                It.Is<NotificationOutboxEnqueueCommand>(command =>
                    command.Title == "Lịch học đã thay đổi" &&
                    command.Summary == "Lớp Math 9A đã hủy 3 buổi học Thứ 4 từ 12/08/2026."),
                It.IsAny<CancellationToken>()),
            Times.Once);
        fixture.UnitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteSession_SameWeekdayFollowingScope_KeepsSameWeekdaySessionWithAssignments()
    {
        var fixture = CreateDeleteScopeFixture(sessionIndexesWithAssignments: [4], days: SameWeekdayDays);

        var result = await fixture.Sut.DeleteSessionAsync(
            fixture.Sessions[1].SessionId,
            DeleteSessionScope.SameWeekdayFollowing);

        result.DeletedCount.Should().Be(2);
        result.KeptCount.Should().Be(1);
        result.Message.Should().Be("Đã xóa 2 buổi học Thứ 4. Giữ lại 1 buổi đã diễn ra, đã điểm danh hoặc có bài tập.");
        fixture.Sessions.Select(session => session.IsDeleted)
            .Should().Equal(false, true, false, false, false, false, false, true);
        fixture.Pattern.DaysOfWeek.Should().Be("Monday,Friday");
        fixture.Pattern.RepeatEndType.Should().Be(nameof(RepeatEndType.None));
        fixture.Pattern.EndDate.Should().BeNull();
    }

    [Fact]
    public async Task DeleteSession_SameWeekdayFollowingScope_SingleWeekdayPattern_BehavesLikeFollowing()
    {
        var fixture = CreateDeleteScopeFixture();
        fixture.Pattern.DaysOfWeek = "1";

        var result = await fixture.Sut.DeleteSessionAsync(
            fixture.Sessions[2].SessionId,
            DeleteSessionScope.SameWeekdayFollowing);

        result.DeletedCount.Should().Be(3);
        result.Message.Should().Be("Đã xóa 3 buổi học.");
        fixture.Sessions.Select(session => session.IsDeleted).Should().Equal(false, false, true, true, true);
        fixture.Pattern.DaysOfWeek.Should().Be("1");
        fixture.Pattern.EndDate.Should().Be(Utc(2026, 8, 12, 0, 0));
        fixture.Pattern.RepeatEndType.Should().Be(nameof(RepeatEndType.UntilDate));
    }

    [Fact]
    public async Task PreviewDeleteSession_MultiWeekdayPattern_ReturnsSameWeekdayCounts()
    {
        var fixture = CreateDeleteScopeFixture(sessionIndexesWithAssignments: [4], days: SameWeekdayDays);

        var preview = await fixture.Sut.PreviewDeleteSessionAsync(fixture.Sessions[1].SessionId);

        preview.SameWeekday.Should().Be(new DeleteScopePreviewDto(2, 1));
        preview.Following.Should().Be(new DeleteScopePreviewDto(6, 1));
        fixture.Sessions.Should().OnlyContain(session => !session.IsDeleted);
        fixture.Pattern.DaysOfWeek.Should().Be("1,3,5");
    }

    [Fact]
    public async Task PreviewDeleteSession_SingleWeekdayPattern_ReturnsNoSameWeekdayScope()
    {
        var fixture = CreateDeleteScopeFixture();
        fixture.Pattern.DaysOfWeek = "Monday";

        var preview = await fixture.Sut.PreviewDeleteSessionAsync(fixture.Sessions[2].SessionId);

        preview.Following.Should().NotBeNull();
        preview.SameWeekday.Should().BeNull();
    }

    [Fact]
    public async Task GetSession_PastSession_ReturnsCompletedStatus()
    {
        var now = Utc(2026, 8, 24, 16, 0);
        var session = CreateSession();
        session.Status = SessionStatus.Scheduled.ToString();
        session.StartDateTime = now.AddHours(-3);
        session.EndDateTime = now.AddHours(-1);

        var userId = Guid.NewGuid();
        var teacherId = session.Class.TeacherId;
        var user = CreateTeacherUser(userId, teacherId);
        var users = CreateUserRepository(user);

        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            users.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var result = await sut.GetSessionAsync(session.SessionId);

        result.Should().NotBeNull();
        result.Status.Should().Be(SessionStatus.Completed.ToString());
    }

    [Theory]
    [InlineData("Cancelled", "  Giáo viên bận  ", "Giáo viên bận")]
    [InlineData("cancelled", "   ", null)]
    [InlineData("CANCELLED", null, null)]
    [InlineData(" Cancelled ", "Lý do", "Lý do")]
    public async Task UpdateSessionStatus_ScheduledToCancelled_NormalizesReasonAndPreservesSession(
        string status,
        string? reason,
        string? expectedReason)
    {
        var now = Utc(2026, 8, 20, 1, 30);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var originalSessionId = session.SessionId;
        var originalPatternId = Guid.NewGuid();
        session.PatternId = originalPatternId;
        session.Lesson = new Lesson { LessonId = Guid.NewGuid(), Title = "Lesson" };
        var originalLesson = session.Lesson;
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var result = await sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(status, reason));

        result.Status.Should().Be(SessionStatus.Cancelled.ToString());
        result.CancellationReason.Should().Be(expectedReason);
        session.SessionId.Should().Be(originalSessionId);
        session.PatternId.Should().Be(originalPatternId);
        session.Lesson.Should().BeSameAs(originalLesson);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateSessionStatus_ScheduledToCancelled_EnqueuesCancelledSummaryWithUniqueOperationKey()
    {
        var now = Utc(2026, 8, 20, 1, 30);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var outbox = new Mock<INotificationOutboxWriter>();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now),
            notificationOutboxWriter: outbox.Object);

        await sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(SessionStatus.Cancelled.ToString(), null));

        var expectedKey = $"schedule.cancelled:{session.SessionId:D}:{now.Ticks}";
        outbox.Verify(
            x => x.EnqueueAsync(
                It.Is<NotificationOutboxEnqueueCommand>(command =>
                    command.OperationKey == expectedKey &&
                    command.Title == "Buổi học đã hủy" &&
                    command.Summary == "Buổi học lớp Math 9A 08:00–09:30 Thứ 5 20/08/2026 đã bị hủy."),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("scheduled")]
    [InlineData("SCHEDULED")]
    [InlineData(" Scheduled ")]
    public async Task UpdateSessionStatus_CancelledToScheduled_NormalizesStatusRestoresAtomicallyAndClearsReason(
        string status)
    {
        var now = Utc(2026, 8, 20, 1, 30);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = SessionStatus.Cancelled.ToString();
        session.CancellationReason = "Giáo viên bận";
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                session.Class.TeacherId,
                session.SessionId,
                session.StartDateTime,
                session.EndDateTime,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var unitOfWork = CreateTransactionalUnitOfWork();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var result = await sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(status, "ignored"));

        result.Status.Should().Be(SessionStatus.Scheduled.ToString());
        result.CancellationReason.Should().BeNull();
        unitOfWork.Verify(x => x.ExecuteInTransactionAsync(
            It.IsAny<Func<CancellationToken, Task>>(),
            It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateSessionStatus_CancelledToScheduled_EnqueuesRestoredSummary()
    {
        var now = Utc(2026, 8, 20, 1, 30);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = SessionStatus.Cancelled.ToString();
        session.CancellationReason = "Giáo viên bận";
        var outbox = new Mock<INotificationOutboxWriter>();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                session.Class.TeacherId,
                session.SessionId,
                session.StartDateTime,
                session.EndDateTime,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now),
            notificationOutboxWriter: outbox.Object);

        await sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(SessionStatus.Scheduled.ToString(), null));

        outbox.Verify(
            x => x.EnqueueAsync(
                It.Is<NotificationOutboxEnqueueCommand>(command =>
                    command.Title == "Buổi học đã khôi phục" &&
                    command.Summary == "Buổi học lớp Math 9A 08:00–09:30 Thứ 5 20/08/2026 đã được khôi phục." &&
                    command.OperationKey == $"schedule.restored:{session.SessionId:D}:{now.Ticks}"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateSessionStatus_RestoreOverlap_DoesNotChangeSession()
    {
        var now = Utc(2026, 8, 20, 1, 30);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = SessionStatus.Cancelled.ToString();
        session.CancellationReason = "Giáo viên bận";
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                session.Class.TeacherId,
                session.SessionId,
                session.StartDateTime,
                session.EndDateTime,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var unitOfWork = CreateTransactionalUnitOfWork();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var act = () => sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(SessionStatus.Scheduled.ToString(), null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.Overlap");
        session.Status.Should().Be(SessionStatus.Cancelled.ToString());
        session.CancellationReason.Should().Be("Giáo viên bận");
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSessionStatus_SerializationConflict_RestoresTrackedStateAndReturnsOverlap()
    {
        var now = Utc(2026, 8, 20, 1, 30);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = SessionStatus.Cancelled.ToString();
        session.CancellationReason = "Giáo viên bận";
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        schedules.Setup(x => x.HasTeacherOverlapAsync(
                session.Class.TeacherId,
                session.SessionId,
                session.StartDateTime,
                session.EndDateTime,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        unitOfWork.Setup(x => x.ExecuteInTransactionAsync(
                It.IsAny<Func<CancellationToken, Task>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (Func<CancellationToken, Task> operation, CancellationToken cancellationToken) =>
            {
                await operation(cancellationToken);
                throw new TransactionConflictException(
                    "Concurrent update",
                    new InvalidOperationException());
            });
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var act = () => sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(SessionStatus.Scheduled.ToString(), null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.Overlap");
        session.Status.Should().Be(SessionStatus.Cancelled.ToString());
        session.CancellationReason.Should().Be("Giáo viên bận");
    }

    [Fact]
    public async Task UpdateSessionStatus_SameCancelledStatusAfterEnd_IsIdempotent()
    {
        var now = Utc(2026, 8, 20, 3, 0);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = SessionStatus.Cancelled.ToString();
        session.CancellationReason = "Lý do hiện tại";
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var unitOfWork = new Mock<IUnitOfWork>();
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            unitOfWork.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var result = await sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(SessionStatus.Cancelled.ToString(), "Lý do mới"));

        result.Status.Should().Be(SessionStatus.Cancelled.ToString());
        result.CancellationReason.Should().Be("Lý do hiện tại");
        unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(SessionStatus.Scheduled)]
    [InlineData(SessionStatus.Completed)]
    public async Task UpdateSessionStatus_AtOrAfterEnd_ThrowsStatusLocked(SessionStatus storedStatus)
    {
        var now = Utc(2026, 8, 20, 2, 30);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = storedStatus.ToString();
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var act = () => sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(SessionStatus.Cancelled.ToString(), null));

        await act.Should().ThrowAsync<ConflictException>()
            .Where(exception => exception.Code == "Schedule.Session.StatusLocked");
    }

    [Fact]
    public async Task UpdateSessionStatus_UnsupportedTarget_ThrowsInvalidStatusTransition()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object);

        var act = () => sut.UpdateSessionStatusAsync(
            Guid.NewGuid(),
            new UpdateSessionStatusInput(SessionStatus.Completed.ToString(), null));

        await act.Should().ThrowAsync<BadRequestException>()
            .Where(exception => exception.Code == "Schedule.Session.InvalidStatusTransition");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Unknown")]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2")]
    public async Task UpdateSessionStatus_InvalidOrNumericTarget_ThrowsInvalidStatusTransition(string? status)
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAuthenticated(Guid.NewGuid()).Object);

        var act = () => sut.UpdateSessionStatusAsync(
            Guid.NewGuid(),
            new UpdateSessionStatusInput(status!, null));

        await act.Should().ThrowAsync<BadRequestException>()
            .Where(exception => exception.Code == "Schedule.Session.InvalidStatusTransition");
    }

    [Fact]
    public async Task UpdateSessionStatus_MissingOrSoftDeletedSession_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var user = CreateTeacherUser(userId, Guid.NewGuid());
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(sessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassSession?)null);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(user).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.UpdateSessionStatusAsync(
            sessionId,
            new UpdateSessionStatusInput(SessionStatus.Cancelled.ToString(), null));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task UpdateSessionStatus_NonOwnerTeacher_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var session = CreateSession();
        var otherTeacher = CreateTeacherUser(userId, Guid.NewGuid());
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(otherTeacher).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);

        var act = () => sut.UpdateSessionStatusAsync(
            session.SessionId,
            new UpdateSessionStatusInput(SessionStatus.Cancelled.ToString(), null));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetSession_CancelledAfterEnd_ReturnsCancelledWithReason()
    {
        var now = Utc(2026, 8, 20, 3, 0);
        var userId = Guid.NewGuid();
        var session = CreateSession();
        session.Status = SessionStatus.Cancelled.ToString();
        session.CancellationReason = "Giáo viên bận";
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetSessionWithDetailsAsync(session.SessionId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            CreateUserRepository(CreateTeacherUser(userId, session.Class.TeacherId)).Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object,
            dateTime: Mock.Of<IDateTime>(value => value.UtcNow == now));

        var result = await sut.GetSessionAsync(session.SessionId);

        result.Status.Should().Be(SessionStatus.Cancelled.ToString());
        result.CancellationReason.Should().Be("Giáo viên bận");
    }

    #endregion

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

    #region Thống kê buổi học của giáo viên

    [Fact]
    public async Task GetTeacherSessionStats_ClassifiesSessions_AndCourseProgressIgnoresRange()
    {
        var userId = Guid.NewGuid();
        var math = StatsClass("Toán 9A", ClassStatus.Active);
        var rangeStart = Utc(2026, 9, 1, 0, 0);
        var rangeEnd = Utc(2026, 10, 1, 0, 0);
        var (sut, schedules) = CreateStatsSut(userId, [math],
        [
            new SessionStatusCountRow(math.ClassId, "Completed", true, true, 2),
            new SessionStatusCountRow(math.ClassId, "Scheduled", true, true, 3), // ended, not marked: still taught
            new SessionStatusCountRow(math.ClassId, "Scheduled", false, true, 4),
            new SessionStatusCountRow(math.ClassId, "Cancelled", true, true, 1),
            new SessionStatusCountRow(math.ClassId, "Completed", true, false, 5), // before the range
            new SessionStatusCountRow(math.ClassId, "Scheduled", false, false, 6), // after the range
            new SessionStatusCountRow(math.ClassId, "Cancelled", false, false, 7),
        ]);

        var result = await sut.GetTeacherSessionStatsAsync(rangeStart, rangeEnd);

        var row = result.Classes.Should().ContainSingle().Subject;
        row.RangeTaught.Should().Be(5);
        row.RangeUpcoming.Should().Be(4);
        row.RangeCancelled.Should().Be(1);
        row.RangeTotal.Should().Be(9);
        row.CourseTaught.Should().Be(10);
        row.CourseTotal.Should().Be(20);
        result.Summary.RangeTotal.Should().Be(9);
        result.Summary.RangeTaught.Should().Be(5);
        result.Summary.RangeUpcoming.Should().Be(4);
        result.Summary.RangeCancelled.Should().Be(1);
        result.DateRange.StartDate.Should().Be(rangeStart);
        schedules.Verify(x => x.GetSessionStatusCountsAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == math.ClassId),
            It.IsAny<DateTime>(),
            rangeStart,
            rangeEnd,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetTeacherSessionStats_ListsClassesWithoutSessions_AndCountsClassStatuses()
    {
        var userId = Guid.NewGuid();
        var done = StatsClass("A - đã xong", ClassStatus.Completed);
        var active = StatsClass("Z - đang dạy", ClassStatus.Active);
        var draft = StatsClass("B - nháp", ClassStatus.Draft);
        var (sut, _) = CreateStatsSut(userId, [done, active, draft], []);

        var result = await sut.GetTeacherSessionStatsAsync(Utc(2026, 9, 1, 0, 0), Utc(2026, 9, 8, 0, 0));

        result.Classes.Select(x => x.ClassName).Should().Equal("Z - đang dạy", "A - đã xong", "B - nháp");
        result.Classes.Should().OnlyContain(x => x.CourseTotal == 0 && x.RangeTotal == 0 && x.RangeCancelled == 0);
        result.Classes[0].SubjectName.Should().Be("Toán");
        result.Summary.ClassCount.Should().Be(3);
        result.Summary.ActiveClassCount.Should().Be(1);
        result.Summary.CompletedClassCount.Should().Be(1);
        result.Summary.DraftClassCount.Should().Be(1);
        result.Summary.ArchivedClassCount.Should().Be(0);
    }

    [Fact]
    public async Task GetTeacherSessionStats_EndNotAfterStart_ThrowsBadRequest()
    {
        var (sut, _) = CreateStatsSut(Guid.NewGuid(), [], []);

        var act = () => sut.GetTeacherSessionStatsAsync(Utc(2026, 9, 8, 0, 0), Utc(2026, 9, 8, 0, 0));

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task GetTeacherSessionStats_Anonymous_ThrowsUnauthorized()
    {
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAnonymous().Object);

        var act = () => sut.GetTeacherSessionStatsAsync(Utc(2026, 9, 1, 0, 0), Utc(2026, 9, 8, 0, 0));

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    private static ClassEntity StatsClass(string name, ClassStatus status)
        => new()
        {
            ClassId = Guid.NewGuid(),
            ClassName = name,
            Status = status.ToString(),
            Subject = new Subject { SubjectName = "Toán" },
        };

    private static (ScheduleService Sut, Mock<IScheduleRepository> Schedules) CreateStatsSut(
        Guid userId,
        List<ClassEntity> classes,
        List<SessionStatusCountRow> counts)
    {
        var schedules = new Mock<IScheduleRepository>();
        schedules.Setup(x => x.GetTeacherOwnedClassesAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classes);
        schedules.Setup(x => x.GetSessionStatusCountsAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(counts);
        var sut = CreateSut(
            Mock.Of<IClassRepository>(),
            Mock.Of<IUserRepository>(),
            MockCurrentUser.CreateAuthenticated(userId).Object,
            schedules.Object);
        return (sut, schedules);
    }

    #endregion

    private static ScheduleService CreateSut(
        IClassRepository classes,
        IUserRepository users,
        ICurrentUser currentUser,
        IScheduleRepository? scheduleRepository = null,
        IUnitOfWork? unitOfWork = null,
        IValidator<UpdateSessionInput>? updateValidator = null,
        IValidator<UpdateSessionStatusInput>? updateStatusValidator = null,
        IValidator<CreateScheduleInput>? createValidator = null,
        IValidator<UpdatePatternInput>? updatePatternValidator = null,
        IValidator<ConvertToRecurringInput>? convertValidator = null,
        IDateTime? dateTime = null,
        IAssignmentRepository? assignmentRepository = null,
        INotificationOutboxWriter? notificationOutboxWriter = null)
    {
        var clock = dateTime ?? Mock.Of<IDateTime>(value =>
            value.UtcNow == new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc));
        var persistence = unitOfWork ?? CreateTransactionalUnitOfWork().Object;

        return new ScheduleService(
            scheduleRepository ?? Mock.Of<IScheduleRepository>(),
            classes,
            users,
            persistence,
            assignmentRepository ?? CreateEmptyAssignmentRepository().Object,
            updateValidator ?? new UpdateSessionInputValidator(),
            updateStatusValidator ?? new UpdateSessionStatusInputValidator(),
            updatePatternValidator ?? new UpdatePatternInputValidator(clock),
            convertValidator ?? new ConvertToRecurringInputValidator(),
            currentUser,
            clock,
            createValidator ?? new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance,
            notificationOutboxWriter ?? Mock.Of<INotificationOutboxWriter>());
    }

    private static Mock<IAssignmentRepository> CreateEmptyAssignmentRepository()
    {
        var assignments = new Mock<IAssignmentRepository>();
        assignments
            .Setup(x => x.GetPublishedAssignmentProgressBySessionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAssignmentProgressQueryResult([], 0, new Dictionary<Guid, int>()));
        return assignments;
    }

    private static Mock<IUnitOfWork> CreateTransactionalUnitOfWork()
    {
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(x => x.ExecuteInTransactionAsync(
                It.IsAny<Func<CancellationToken, Task>>(),
                It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task> operation, CancellationToken cancellationToken) =>
                operation(cancellationToken));
        unitOfWork.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return unitOfWork;
    }
}

