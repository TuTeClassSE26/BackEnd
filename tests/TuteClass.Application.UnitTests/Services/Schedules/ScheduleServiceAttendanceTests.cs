using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public class ScheduleServiceAttendanceTests
{
    private static readonly DateTime Start = new(2026, 9, 27, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(-1, false, "NotStarted")]
    [InlineData(0, false, null)]
    [InlineData(59, false, null)]
    [InlineData(60, false, "NeverOpened")]
    [InlineData(60, true, null)]
    [InlineData(1499, true, null)]
    [InlineData(1500, true, null)]
    [InlineData(1501, true, null)]
    [InlineData(1501, false, "NeverOpened")]
    public void Policy_enforces_exact_boundaries(int minutes, bool opened, string? reason)
    {
        AttendancePolicy.LockReason(new ClassSession { StartDateTime = Start, EndDateTime = Start.AddHours(1) },
            opened, Start.AddMinutes(minutes)).Should().Be(reason);
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Completed")]
    public void Non_running_session_cannot_open(string status)
    {
        AttendancePolicy.LockReason(new ClassSession { StartDateTime = Start, EndDateTime = Start.AddHours(1), Status = status },
            false, Start.AddMinutes(1)).Should().Be(status);
    }

    [Fact]
    public async Task First_save_freezes_roster_persists_status_and_audit()
    {
        var f = new Fixture();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        sheet.EditableUntil.Should().BeNull();
        var result = await f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, "Present"), default);
        result.Version.Should().Be(1);
        result.HasOpened.Should().BeTrue();
        result.Students.Single().Status.Should().Be("Present");
        f.Session.Lesson!.AttendanceStudents.Single().StudentId.Should().Be(f.StudentId);
        f.Session.Lesson.Attendances.Single().Status.Should().Be("Present");
        f.Uow.Verify(x => x.SaveChangesAsync(default), Times.Once);
    }

    [Fact]
    public async Task Unchanged_save_does_not_open_sheet_or_write()
    {
        var f = new Fixture();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        var result = await f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, null), default);
        result.HasOpened.Should().BeFalse();
        f.Uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Switch_off_updates_absent_without_deleting_record()
    {
        var f = new Fixture(); f.Open();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        var result = await f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, "Absent"), default);
        result.Students.Single().Status.Should().Be("Absent");
        f.Session.Lesson!.Attendances.Single().IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Cannot_clear_saved_attendance()
    {
        var f = new Fixture(); f.Open();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        await FluentActions.Invoking(() => f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, null), default))
            .Should().ThrowAsync<BadRequestException>();
        f.Uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Stale_version_is_rejected_before_mutation()
    {
        var f = new Fixture(); f.Open();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        await FluentActions.Invoking(() => f.Service.SaveAttendanceAsync(f.Session.SessionId,
            f.Input(sheet, "Absent") with { ExpectedVersion = 0 }, default)).Should().ThrowAsync<ConflictException>();
        f.Session.Lesson!.Attendances.Single().Status.Should().Be("Present");
    }

    [Fact]
    public async Task Roster_change_is_rejected_before_mutation()
    {
        var f = new Fixture();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        await FluentActions.Invoking(() => f.Service.SaveAttendanceAsync(f.Session.SessionId,
            f.Input(sheet, "Present") with { RosterToken = "old" }, default)).Should().ThrowAsync<ConflictException>();
        f.Uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Late")]
    [InlineData("")]
    public async Task Invalid_status_rejected(string status)
    {
        var f = new Fixture();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        await FluentActions.Invoking(() => f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, status), default))
            .Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Foreign_or_duplicate_students_rejected_atomically()
    {
        var f = new Fixture();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        foreach (var rows in new[] {
            new[] { new SaveAttendanceStudent(Guid.NewGuid(), "Present") },
            new[] { new SaveAttendanceStudent(f.StudentId, "Present"), new SaveAttendanceStudent(f.StudentId, "Absent") },
            Array.Empty<SaveAttendanceStudent>()
        })
            await FluentActions.Invoking(() => f.Service.SaveAttendanceAsync(f.Session.SessionId,
                new(sheet.Version, sheet.RosterToken, rows), default)).Should().ThrowAsync<BadRequestException>();
        f.Uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Other_teacher_and_student_cannot_read_or_write_sheet()
    {
        var f = new Fixture();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        f.User.TeacherProfile = new TeacherProfile();
        await FluentActions.Invoking(() => f.Service.GetAttendanceAsync(f.Session.SessionId, default)).Should().ThrowAsync<ForbiddenException>();
        f.User.TeacherProfile = null;
        f.User.StudentProfile = new StudentProfile { StudentId = f.StudentId };
        await FluentActions.Invoking(() => f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, "Present"), default))
            .Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Time_is_rechecked_after_waiting_for_lock()
    {
        var f = new Fixture();
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        f.Clock.SetupGet(x => x.UtcNow).Returns(Start.AddHours(1));
        await FluentActions.Invoking(() => f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, "Present"), default))
            .Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Get_attendance_after_session_ends_saves_present_and_stays_editable()
    {
        var f = new Fixture();
        f.Clock.SetupGet(x => x.UtcNow).Returns(Start.AddHours(25));
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        sheet.HasOpened.Should().BeTrue();
        sheet.CanEdit.Should().BeTrue();
        sheet.LockReason.Should().BeNull();
        sheet.Students.Single().Status.Should().Be("Present");
        f.Uow.Verify(x => x.SaveChangesAsync(default), Times.Once);
        var result = await f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, "Absent"), default);
        result.Students.Single().Status.Should().Be("Absent");
    }

    [Fact]
    public async Task System_skips_missing_completed_session_without_failing_the_batch()
    {
        var f = new Fixture();
        var missing = Guid.NewGuid();
        f.Clock.SetupGet(x => x.UtcNow).Returns(Start.AddHours(25));
        f.Repository.Setup(x => x.GetCompletedSessionsWithoutAttendanceAsync(
                It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync([missing, f.Session.SessionId]);
        f.Repository.Setup(x => x.GetAttendanceSessionAsync(missing, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClassSession?)null);

        (await f.Service.SaveDefaultAttendanceForCompletedSessionsAsync()).Should().Be(1);
        f.Session.Lesson!.Attendances.Single().Status.Should().Be("Present");
    }

    [Fact]
    public async Task Saved_sheet_remains_editable_after_twenty_four_hours()
    {
        var f = new Fixture(); f.Open();
        f.Clock.SetupGet(x => x.UtcNow).Returns(Start.AddHours(25));
        var sheet = await f.Service.GetAttendanceAsync(f.Session.SessionId, default);
        sheet.CanEdit.Should().BeTrue();
        sheet.EditableUntil.Should().BeNull();
        var result = await f.Service.SaveAttendanceAsync(f.Session.SessionId, f.Input(sheet, "Absent"), default);
        result.Students.Single().Status.Should().Be("Absent");
        f.Uow.Verify(x => x.SaveChangesAsync(default), Times.Once);
    }

    [Fact]
    public async Task Student_result_from_saved_sheet_is_not_final_after_twenty_four_hours()
    {
        var f = new Fixture(); f.Open();
        f.Clock.SetupGet(x => x.UtcNow).Returns(Start.AddHours(25));
        f.User.TeacherProfile = null;
        f.User.StudentProfile = new StudentProfile { StudentId = f.StudentId };

        var result = await f.Service.GetMyAttendanceAsync(f.Session.SessionId, default);

        result.Status.Should().Be("Present");
        result.EditableUntil.Should().BeNull();
        result.IsFinal.Should().BeFalse();
    }

    [Fact]
    public async Task Completed_unsaved_session_is_saved_present_once_by_system()
    {
        var f = new Fixture();
        f.Clock.SetupGet(x => x.UtcNow).Returns(Start.AddHours(25));
        f.Repository.Setup(x => x.GetCompletedSessionsWithoutAttendanceAsync(
                It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync([f.Session.SessionId]);
        f.Repository.Setup(x => x.GetAttendanceStudentsAtSessionAsync(
                f.Session.ClassId, Start, Start.AddHours(1), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new(f.StudentId, "Nguyen An", null, null, null)]);

        (await f.Service.SaveDefaultAttendanceForCompletedSessionsAsync()).Should().Be(1);
        f.Session.Lesson!.AttendanceStudents.Single().StudentId.Should().Be(f.StudentId);
        f.Session.Lesson.Attendances.Single().Status.Should().Be("Present");
        f.Session.Lesson.AttendanceSavedByUserId.Should().BeNull();
        (await f.Service.SaveDefaultAttendanceForCompletedSessionsAsync()).Should().Be(0);
        f.Uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task System_does_not_override_teacher_attendance()
    {
        var f = new Fixture(); f.Open();
        f.Clock.SetupGet(x => x.UtcNow).Returns(Start.AddHours(25));
        f.Repository.Setup(x => x.GetCompletedSessionsWithoutAttendanceAsync(
                It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync([f.Session.SessionId]);

        (await f.Service.SaveDefaultAttendanceForCompletedSessionsAsync()).Should().Be(0);
        f.Session.Lesson!.Attendances.Single().Status.Should().Be("Present");
        f.Uow.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Former_student_in_snapshot_can_read_only_own_result()
    {
        var f = new Fixture(); f.Open();
        f.User.TeacherProfile = null;
        f.User.StudentProfile = new StudentProfile { StudentId = f.StudentId };
        var result = await f.Service.GetMyAttendanceAsync(f.Session.SessionId, default);
        result.Status.Should().Be("Present");
        result.IsInRoster.Should().BeTrue();
        f.User.StudentProfile.StudentId = Guid.NewGuid();
        await FluentActions.Invoking(() => f.Service.GetMyAttendanceAsync(f.Session.SessionId, default)).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Calendar_teacher_omits_attendance_status()
    {
        var f = new Fixture();
        f.Session.Class.ClassName = "Toán 9A";
        f.Repository.Setup(x => x.GetUserAccessibleClassesAsync(f.User.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([f.Session.Class]);
        f.Repository.Setup(x => x.GetSessionsForCalendarAsync(
                It.IsAny<List<Guid>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([f.Session]);

        var result = await f.Service.GetCalendarAsync(Start, Start.AddDays(1));

        result.Sessions.Single().MyAttendanceStatus.Should().BeNull();
        f.Repository.Verify(
            x => x.GetAttendanceStatusesForStudentAsync(
                It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData("Present", "Present")]
    [InlineData("Absent", "Absent")]
    public async Task Calendar_student_maps_recorded_attendance(string stored, string expected)
    {
        var f = new Fixture();
        f.User.TeacherProfile = null;
        f.User.StudentProfile = new StudentProfile { StudentId = f.StudentId };
        f.Session.Class.ClassName = "Toán 9A";
        f.Repository.Setup(x => x.GetUserAccessibleClassesAsync(f.User.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([f.Session.Class]);
        f.Repository.Setup(x => x.GetSessionsForCalendarAsync(
                It.IsAny<List<Guid>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([f.Session]);
        f.Repository.Setup(x => x.GetAttendanceStatusesForStudentAsync(
                It.IsAny<IReadOnlyList<Guid>>(), f.StudentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [f.Session.SessionId] = stored });

        var result = await f.Service.GetCalendarAsync(Start, Start.AddDays(1));

        result.Sessions.Single().MyAttendanceStatus.Should().Be(expected);
    }

    [Fact]
    public async Task Calendar_student_unmarked_session_has_null_attendance()
    {
        var f = new Fixture();
        f.User.TeacherProfile = null;
        f.User.StudentProfile = new StudentProfile { StudentId = f.StudentId };
        f.Session.Class.ClassName = "Toán 9A";
        f.Repository.Setup(x => x.GetUserAccessibleClassesAsync(f.User.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([f.Session.Class]);
        f.Repository.Setup(x => x.GetSessionsForCalendarAsync(
                It.IsAny<List<Guid>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([f.Session]);
        f.Repository.Setup(x => x.GetAttendanceStatusesForStudentAsync(
                It.IsAny<IReadOnlyList<Guid>>(), f.StudentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await f.Service.GetCalendarAsync(Start, Start.AddDays(1));

        result.Sessions.Single().MyAttendanceStatus.Should().BeNull();
    }

    private sealed class Fixture
    {
        public Guid StudentId { get; } = Guid.NewGuid();
        public Mock<IScheduleRepository> Repository { get; } = new();
        public Mock<IUnitOfWork> Uow { get; } = new();
        public Mock<IDateTime> Clock { get; } = new();
        public User User { get; } = new() { TeacherProfile = new TeacherProfile() };
        public ClassSession Session { get; }
        public ScheduleService Service { get; }
        public Fixture()
        {
            Session = new() { Class = new ClassEntity { TeacherId = User.TeacherProfile!.TeacherId },
                StartDateTime = Start, EndDateTime = Start.AddHours(1), Lesson = new Lesson() };
            Repository.Setup(x => x.GetAttendanceSessionAsync(Session.SessionId, It.IsAny<CancellationToken>())).ReturnsAsync(Session);
            Repository.Setup(x => x.GetActiveAttendanceStudentsAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([new(StudentId, "Nguyen An", null, null, null)]);
            Repository.Setup(x => x.GetAttendanceStudentsAtSessionAsync(
                    It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([new(StudentId, "Nguyen An", null, null, null)]);
            Repository.Setup(x => x.WithAttendanceSessionLockAsync(It.IsAny<Guid>(), It.IsAny<Func<Task<AttendanceSheetDto>>>(), It.IsAny<CancellationToken>()))
                .Returns((Guid _, Func<Task<AttendanceSheetDto>> action, CancellationToken _) => action());
            Repository.Setup(x => x.WithAttendanceSessionLockAsync(It.IsAny<Guid>(), It.IsAny<Func<Task<int>>>(), It.IsAny<CancellationToken>()))
                .Returns((Guid _, Func<Task<int>> action, CancellationToken _) => action());
            var users = new Mock<IUserRepository>();
            users.Setup(x => x.GetByIdWithProfilesAsync(User.UserId, true, It.IsAny<CancellationToken>())).ReturnsAsync(User);
            var current = new Mock<ICurrentUser>();
            current.SetupGet(x => x.IsAuthenticated).Returns(true);
            current.SetupGet(x => x.UserId).Returns(User.UserId);
            Clock.SetupGet(x => x.UtcNow).Returns(Start.AddMinutes(5));
            Service = AttendanceScheduleServiceFactory.Create(Repository.Object, users.Object, current.Object, Clock.Object, Uow.Object);
        }
        public SaveAttendanceInput Input(AttendanceSheetDto sheet, string? status) =>
            new(sheet.Version, sheet.RosterToken, [new(StudentId, status)]);
        public void Open()
        {
            Session.Lesson!.AttendanceOpenedAt = Start;
            Session.Lesson.AttendanceVersion = 1;
            Session.Lesson.AttendanceStudents.Add(new() { StudentId = StudentId, Student = new() { User = new() { FullName = "Nguyen An" } } });
            Session.Lesson.Attendances.Add(new() { StudentId = StudentId, Status = "Present", CheckedAt = Start });
        }
    }
}

