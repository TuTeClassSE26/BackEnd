using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Time;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class ScheduleServiceLessonCommentTests
{
    private readonly Guid _teacherUserId = Guid.NewGuid();
    private readonly Guid _studentUserId = Guid.NewGuid();
    private readonly Guid _otherStudentUserId = Guid.NewGuid();
    private readonly ClassSession _session;
    private readonly Mock<IScheduleRepository> _schedules = new();
    private readonly Mock<IClassRepository> _classes = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<INotificationOutboxWriter> _outbox = new();
    private readonly List<NotificationOutboxEnqueueCommand> _notifications = [];
    private readonly List<Comment> _added = [];

    public ScheduleServiceLessonCommentTests()
    {
        _session = CreateSession(_teacherUserId);
        _schedules.Setup(x => x.GetSessionWithDetailsAsync(_session.SessionId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(_session);
        _schedules.Setup(x => x.AddComment(It.IsAny<Comment>())).Callback<Comment>(_added.Add);
        _outbox.Setup(x => x.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationOutboxEnqueueCommand, CancellationToken>((command, _) => _notifications.Add(command))
            .Returns(Task.CompletedTask);
        _classes.Setup(x => x.GetActiveStudentUserIdsForClassAsync(_session.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([_studentUserId, _otherStudentUserId]);

        RegisterUser(new User
        {
            UserId = _teacherUserId,
            FullName = "Cô Lan",
            TeacherProfile = new TeacherProfile { TeacherId = _session.Class.TeacherId, UserId = _teacherUserId },
        });
        RegisterStudent(_studentUserId, "Minh Anh", active: true);
        RegisterStudent(_otherStudentUserId, "Bảo Khang", active: true);
    }

    #region Sửa thông tin buổi học

    [Fact]
    public async Task UpdateSessionLesson_Teacher_CreatesMissingLessonAndNormalizesFields()
    {
        var result = await Sut(_teacherUserId).UpdateSessionLessonAsync(
            _session.SessionId,
            new UpdateSessionLessonInput("  Phương trình bậc hai  ", "Ôn tập công thức nghiệm", "   "));

        _schedules.Verify(x => x.AddAttendanceLesson(It.Is<Lesson>(l => l.SessionId == _session.SessionId)), Times.Once);
        result.Title.Should().Be("Phương trình bậc hai");
        result.ContentSummary.Should().Be("Ôn tập công thức nghiệm");
        result.TeacherNote.Should().BeNull();
    }

    [Fact]
    public async Task UpdateSessionLesson_AfterAttendance_StillAllowed()
    {
        _session.Lesson = new Lesson { SessionId = _session.SessionId, Title = "Cũ", AttendanceOpenedAt = Utc(2026, 8, 20) };

        var result = await Sut(_teacherUserId).UpdateSessionLessonAsync(
            _session.SessionId,
            new UpdateSessionLessonInput("Mới", null, "Nhớ mang máy tính"));

        result.Title.Should().Be("Mới");
        result.TeacherNote.Should().Be("Nhớ mang máy tính");
        _schedules.Verify(x => x.AddAttendanceLesson(It.IsAny<Lesson>()), Times.Never);
    }

    [Fact]
    public async Task UpdateSessionLesson_StudentOrOtherTeacher_Forbidden()
    {
        var otherTeacher = Guid.NewGuid();
        RegisterUser(new User
        {
            UserId = otherTeacher,
            TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = otherTeacher },
        });
        var input = new UpdateSessionLessonInput("Tên", null, null);

        await FluentActions.Awaiting(() => Sut(_studentUserId).UpdateSessionLessonAsync(_session.SessionId, input))
            .Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Sut(otherTeacher).UpdateSessionLessonAsync(_session.SessionId, input))
            .Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task UpdateSessionLesson_TitleTooLong_ThrowsValidation()
    {
        var act = () => Sut(_teacherUserId).UpdateSessionLessonAsync(
            _session.SessionId,
            new UpdateSessionLessonInput(new string('a', 256), null, null));

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task GetSession_Student_DoesNotReceiveTeacherNote()
    {
        _session.Lesson = new Lesson { SessionId = _session.SessionId, Title = "Bài 1", TeacherNote = "Riêng tư" };
        var assignments = new Mock<IAssignmentRepository>();
        assignments.Setup(x => x.GetPublishedAssignmentProgressBySessionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAssignmentProgressQueryResult([], 0, new Dictionary<Guid, int>()));

        var student = await Sut(_studentUserId, assignments.Object).GetSessionAsync(_session.SessionId);
        var teacher = await Sut(_teacherUserId, assignments.Object).GetSessionAsync(_session.SessionId);

        student.Lesson!.TeacherNote.Should().BeNull();
        teacher.Lesson!.TeacherNote.Should().Be("Riêng tư");
    }

    #endregion

    #region Bình luận

    [Fact]
    public async Task CreateComment_CancelledSession_ThrowsConflict()
    {
        _session.Status = SessionStatus.Cancelled.ToString();

        var act = () => Sut(_studentUserId).CreateSessionCommentAsync(
            _session.SessionId,
            new CreateSessionCommentInput("Em hỏi", null));

        await act.Should().ThrowAsync<ConflictException>();
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateComment_Teacher_NotifiesActiveStudentsOnly()
    {
        var result = await Sut(_teacherUserId).CreateSessionCommentAsync(
            _session.SessionId,
            new CreateSessionCommentInput("  Các em xem lại bài 2  ", null));

        _added.Should().ContainSingle().Which.Content.Should().Be("Các em xem lại bài 2");
        result.Author.Role.Should().Be("Teacher");
        result.CanEdit.Should().BeTrue();
        var notification = _notifications.Should().ContainSingle().Subject;
        notification.EventType.Should().Be(NotificationEventTypes.SessionCommentCreated);
        notification.RelatedEntityType.Should().Be("ClassSession");
        notification.RelatedEntityId.Should().Be(_session.SessionId);
        notification.RecipientUserIds.Should().BeEquivalentTo([_studentUserId, _otherStudentUserId]);
    }

    [Fact]
    public async Task CreateComment_ReplyToReply_AttachesToRootAndNotifiesTeacherAndRepliedAuthor()
    {
        var lesson = GiveLesson();
        var root = Comment(lesson, _teacherUserId, "Câu hỏi của cô", parent: null);
        var reply = Comment(lesson, _otherStudentUserId, "Ý kiến của Khang", parent: root);
        _schedules.Setup(x => x.GetLessonCommentAsync(lesson.LessonId, reply.CommentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reply);

        var result = await Sut(_studentUserId).CreateSessionCommentAsync(
            _session.SessionId,
            new CreateSessionCommentInput("Em đồng ý", reply.CommentId));

        result.ParentCommentId.Should().Be(root.CommentId);
        _notifications.Should().ContainSingle()
            .Which.RecipientUserIds.Should().BeEquivalentTo([_teacherUserId, _otherStudentUserId]);
    }

    [Fact]
    public async Task UpdateComment_NotAuthor_Forbidden()
    {
        var lesson = GiveLesson();
        var comment = Comment(lesson, _otherStudentUserId, "Của Khang", parent: null);
        _schedules.Setup(x => x.GetLessonCommentAsync(lesson.LessonId, comment.CommentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(comment);

        var act = () => Sut(_studentUserId).UpdateSessionCommentAsync(
            _session.SessionId,
            comment.CommentId,
            new UpdateSessionCommentInput("Sửa trộm"));

        await act.Should().ThrowAsync<ForbiddenException>();
        comment.Content.Should().Be("Của Khang");
    }

    [Fact]
    public async Task DeleteComment_TeacherRemovesStudentCommentAndItsReplies()
    {
        var lesson = GiveLesson();
        var comment = Comment(lesson, _studentUserId, "Bình luận", parent: null);
        var reply = Comment(lesson, _otherStudentUserId, "Trả lời", parent: comment);
        _schedules.Setup(x => x.GetLessonCommentAsync(lesson.LessonId, comment.CommentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(comment);
        _schedules.Setup(x => x.GetCommentRepliesAsync(comment.CommentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([reply]);

        await Sut(_teacherUserId).DeleteSessionCommentAsync(_session.SessionId, comment.CommentId);

        comment.IsDeleted.Should().BeTrue();
        reply.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteComment_StudentOnOthersComment_Forbidden()
    {
        var lesson = GiveLesson();
        var comment = Comment(lesson, _otherStudentUserId, "Của Khang", parent: null);
        _schedules.Setup(x => x.GetLessonCommentAsync(lesson.LessonId, comment.CommentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(comment);

        var act = () => Sut(_studentUserId).DeleteSessionCommentAsync(_session.SessionId, comment.CommentId);

        await act.Should().ThrowAsync<ForbiddenException>();
        comment.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task GetComments_NestsRepliesAndSetsPermissionsPerViewer()
    {
        var lesson = GiveLesson();
        var root = Comment(lesson, _teacherUserId, "Câu hỏi", parent: null);
        var mine = Comment(lesson, _studentUserId, "Của em", parent: root);
        var other = Comment(lesson, _otherStudentUserId, "Của bạn", parent: root);
        _schedules.Setup(x => x.GetLessonCommentsAsync(lesson.LessonId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([root, mine, other]);

        var result = await Sut(_studentUserId).GetSessionCommentsAsync(_session.SessionId);

        result.CanComment.Should().BeTrue();
        var thread = result.Comments.Should().ContainSingle().Subject;
        thread.Author.Role.Should().Be("Teacher");
        thread.CanDelete.Should().BeFalse();
        thread.Replies.Select(x => (x.Content, x.CanEdit, x.CanDelete))
            .Should().Equal(("Của em", true, true), ("Của bạn", false, false));
    }

    [Fact]
    public async Task GetComments_CancelledSession_ReadOnlyWithReason()
    {
        _session.Status = SessionStatus.Cancelled.ToString();

        var result = await Sut(_teacherUserId).GetSessionCommentsAsync(_session.SessionId);

        result.CanComment.Should().BeFalse();
        result.CannotCommentReason.Should().NotBeNullOrWhiteSpace();
        result.Comments.Should().BeEmpty();
    }

    [Fact]
    public void RecipientPolicy_SessionComment_KeepsOnlyTeacherAndActiveStudents()
    {
        var teacher = Guid.NewGuid();
        var active = Guid.NewGuid();
        var left = Guid.NewGuid();

        var result = NotificationRecipientPolicy.FilterEligible(
            NotificationEventTypes.SessionCommentCreated,
            [teacher, active, left],
            teacher,
            [active]);

        result.Should().BeEquivalentTo([teacher, active]);
    }

    #endregion

    private ScheduleService Sut(Guid userId, IAssignmentRepository? assignments = null)
        => new(
            _schedules.Object,
            _classes.Object,
            _users.Object,
            Mock.Of<IUnitOfWork>(),
            assignments ?? Mock.Of<IAssignmentRepository>(),
            new UpdateSessionInputValidator(),
            new UpdateSessionStatusInputValidator(),
            new UpdatePatternInputValidator(Clock()),
            new ConvertToRecurringInputValidator(),
            MockCurrentUser.CreateAuthenticated(userId).Object,
            Clock(),
            new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance,
            _outbox.Object);

    private static IDateTime Clock()
        => Mock.Of<IDateTime>(value => value.UtcNow == new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc));

    private void RegisterUser(User user)
        => _users.Setup(x => x.GetByIdWithProfilesAsync(user.UserId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

    private void RegisterStudent(Guid userId, string name, bool active)
    {
        var studentId = Guid.NewGuid();
        RegisterUser(new User
        {
            UserId = userId,
            FullName = name,
            StudentProfile = new StudentProfile { StudentId = studentId, UserId = userId },
        });
        _classes.Setup(x => x.ActiveEnrollmentExistsAsync(_session.ClassId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(active);
    }

    private Lesson GiveLesson()
    {
        var lesson = new Lesson { LessonId = Guid.NewGuid(), SessionId = _session.SessionId, Title = string.Empty };
        _session.Lesson = lesson;
        return lesson;
    }

    private Comment Comment(Lesson lesson, Guid userId, string content, Comment? parent)
        => new()
        {
            CommentId = Guid.NewGuid(),
            LessonId = lesson.LessonId,
            UserId = userId,
            ParentCommentId = parent?.CommentId,
            Content = content,
            User = new User { UserId = userId, FullName = userId == _teacherUserId ? "Cô Lan" : "Học sinh" },
        };

    private static ClassSession CreateSession(Guid teacherUserId)
    {
        var classId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        return new ClassSession
        {
            SessionId = Guid.NewGuid(),
            ClassId = classId,
            StartDateTime = Utc(2026, 8, 20),
            EndDateTime = Utc(2026, 8, 20).AddMinutes(90),
            Status = SessionStatus.Scheduled.ToString(),
            Class = new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Toán 9A",
                Subject = new Subject { SubjectName = "Toán" },
                Teacher = new TeacherProfile { TeacherId = teacherId, UserId = teacherUserId },
            },
        };
    }

    private static DateTime Utc(int year, int month, int day)
        => new(year, month, day, 1, 0, 0, DateTimeKind.Utc);
}
