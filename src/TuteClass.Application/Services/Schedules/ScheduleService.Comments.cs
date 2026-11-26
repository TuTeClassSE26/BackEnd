using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

public sealed partial class ScheduleService
{
    private const string CommentSessionCancelledCode = "Schedule.Comment.SessionCancelled";
    private const string CommentSessionCancelledMessage = "Buổi học đã hủy nên không thể bình luận.";
    private const string TeacherRole = "Teacher";
    private const string StudentRole = "Student";

    /// <summary>Who the viewer is for a session's comments.</summary>
    private sealed record SessionCommentAccess(bool IsClassTeacher, bool IsParticipant, bool IsCancelled)
    {
        public bool CanWrite => IsParticipant && !IsCancelled;
    }

    public async Task<SessionCommentListDto> GetSessionCommentsAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        var user = await GetCurrentUserAsync(cancellationToken);
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: true,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);
        var access = await ResolveCommentAccessAsync(user, session, allowFormerAttendee: true, cancellationToken);

        var comments = session.Lesson is null
            ? []
            : await scheduleRepository.GetLessonCommentsAsync(session.Lesson.LessonId, cancellationToken);
        var teacherUserId = session.Class.Teacher.UserId;
        var replies = comments
            .Where(comment => comment.ParentCommentId is not null)
            .ToLookup(comment => comment.ParentCommentId!.Value);
        var roots = comments
            .Where(comment => comment.ParentCommentId is null)
            .Select(comment => MapComment(
                comment,
                user,
                access,
                teacherUserId,
                replies[comment.CommentId]
                    .Select(reply => MapComment(reply, user, access, teacherUserId, []))
                    .ToList()))
            .ToList();

        string? reason = null;
        if (!access.CanWrite)
        {
            reason = access.IsCancelled
                ? CommentSessionCancelledMessage
                : "Chỉ giáo viên và học sinh đang học trong lớp mới được bình luận.";
        }

        return new SessionCommentListDto(access.CanWrite, reason, roots);
    }

    public async Task<SessionCommentDto> CreateSessionCommentAsync(
        Guid sessionId,
        CreateSessionCommentInput input,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        await (createSessionCommentInputValidator ?? new CreateSessionCommentInputValidator())
            .ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await GetCurrentUserAsync(cancellationToken);
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: false,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);
        var access = await ResolveCommentAccessAsync(user, session, allowFormerAttendee: false, cancellationToken);
        EnsureCanWriteComment(access);

        var lesson = EnsureSessionLesson(session);
        Comment? parent = null;
        if (input.ParentCommentId is Guid parentId)
        {
            parent = await scheduleRepository.GetLessonCommentAsync(lesson.LessonId, parentId, cancellationToken)
                ?? throw new NotFoundException(nameof(Comment), parentId);
        }

        var comment = new Comment
        {
            UserId = user.UserId,
            LessonId = lesson.LessonId,
            // Replies stay one level deep: a reply to a reply hangs under the same root comment.
            ParentCommentId = parent is null ? null : parent.ParentCommentId ?? parent.CommentId,
            Content = input.Content!.Trim(),
        };
        scheduleRepository.AddComment(comment);

        var teacherUserId = session.Class.Teacher.UserId;
        var recipients = new HashSet<Guid>();
        if (access.IsClassTeacher)
        {
            recipients.UnionWith(
                await classRepository.GetActiveStudentUserIdsForClassAsync(session.ClassId, cancellationToken) ?? []);
        }
        else
        {
            recipients.Add(teacherUserId);
        }

        if (parent is not null)
        {
            recipients.Add(parent.UserId);
        }

        recipients.Remove(user.UserId);
        if (recipients.Count > 0)
        {
            await notificationOutboxWriter.EnqueueAsync(
                NotificationEvents.SessionCommentCreated(
                    comment.CommentId,
                    session.SessionId,
                    session.ClassId,
                    session.Class.ClassName,
                    user.FullName,
                    comment.Content,
                    isReply: parent is not null,
                    recipients.ToList()),
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Session comment created; RequestedByUserId={RequestedByUserId}, SessionId={SessionId}, CommentId={CommentId}, IsReply={IsReply}",
            user.UserId,
            session.SessionId,
            comment.CommentId,
            parent is not null);

        return MapComment(comment, user, access, teacherUserId, [], author: user);
    }

    public async Task<SessionCommentDto> UpdateSessionCommentAsync(
        Guid sessionId,
        Guid commentId,
        UpdateSessionCommentInput input,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        await (updateSessionCommentInputValidator ?? new UpdateSessionCommentInputValidator())
            .ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await GetCurrentUserAsync(cancellationToken);
        var (session, access, comment) = await LoadCommentAsync(sessionId, commentId, user, cancellationToken);
        if (comment.UserId != user.UserId)
        {
            throw new ForbiddenException("Bạn chỉ có thể sửa bình luận của mình.");
        }

        EnsureCanWriteComment(access);
        comment.Content = input.Content!.Trim();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Session comment updated; RequestedByUserId={RequestedByUserId}, SessionId={SessionId}, CommentId={CommentId}",
            user.UserId,
            sessionId,
            commentId);
        return MapComment(comment, user, access, session.Class.Teacher.UserId, []);
    }

    public async Task DeleteSessionCommentAsync(
        Guid sessionId,
        Guid commentId,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        var user = await GetCurrentUserAsync(cancellationToken);
        var (_, access, comment) = await LoadCommentAsync(sessionId, commentId, user, cancellationToken);
        if (!CanDeleteComment(comment, user, access))
        {
            throw new ForbiddenException("Bạn không có quyền xóa bình luận này.");
        }

        comment.IsDeleted = true;
        foreach (var reply in await scheduleRepository.GetCommentRepliesAsync(comment.CommentId, cancellationToken))
        {
            reply.IsDeleted = true;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Session comment deleted; RequestedByUserId={RequestedByUserId}, SessionId={SessionId}, CommentId={CommentId}",
            user.UserId,
            sessionId,
            commentId);
    }

    private async Task<(ClassSession Session, SessionCommentAccess Access, Comment Comment)> LoadCommentAsync(
        Guid sessionId,
        Guid commentId,
        User user,
        CancellationToken cancellationToken)
    {
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: true,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);
        var access = await ResolveCommentAccessAsync(user, session, allowFormerAttendee: false, cancellationToken);
        var comment = session.Lesson is null
            ? null
            : await scheduleRepository.GetLessonCommentAsync(session.Lesson.LessonId, commentId, cancellationToken);
        return (session, access, comment ?? throw new NotFoundException(nameof(Comment), commentId));
    }

    /// <summary>
    /// Class teacher and active students take part; with <paramref name="allowFormerAttendee"/> a student who
    /// attended the session can still read the thread (same rule as viewing the session).
    /// </summary>
    private async Task<SessionCommentAccess> ResolveCommentAccessAsync(
        User user,
        ClassSession session,
        bool allowFormerAttendee,
        CancellationToken cancellationToken)
    {
        var isCancelled = string.Equals(session.Status, SessionStatus.Cancelled.ToString(), StringComparison.Ordinal);
        if (IsClassTeacher(user, session.Class))
        {
            return new SessionCommentAccess(IsClassTeacher: true, IsParticipant: true, isCancelled);
        }

        if (user.StudentProfile is not null)
        {
            if (await classRepository.ActiveEnrollmentExistsAsync(
                    session.ClassId,
                    user.StudentProfile.StudentId,
                    cancellationToken))
            {
                return new SessionCommentAccess(IsClassTeacher: false, IsParticipant: true, isCancelled);
            }

            if (allowFormerAttendee && await scheduleRepository.HasAttendanceAccessAsync(
                    session.SessionId,
                    user.StudentProfile.StudentId,
                    cancellationToken))
            {
                return new SessionCommentAccess(IsClassTeacher: false, IsParticipant: false, isCancelled);
            }
        }

        throw new ForbiddenException("Bạn không có quyền truy cập vào buổi học này.");
    }

    private static void EnsureCanWriteComment(SessionCommentAccess access)
    {
        if (access.IsCancelled)
        {
            throw new ConflictException(CommentSessionCancelledMessage, CommentSessionCancelledCode);
        }

        if (!access.IsParticipant)
        {
            throw new ForbiddenException("Chỉ giáo viên và học sinh đang học trong lớp mới được bình luận.");
        }
    }

    // The class teacher moderates every comment; an author removes their own while still taking part.
    private static bool CanDeleteComment(Comment comment, User user, SessionCommentAccess access)
        => access.IsClassTeacher || (comment.UserId == user.UserId && access.IsParticipant);

    private static SessionCommentDto MapComment(
        Comment comment,
        User viewer,
        SessionCommentAccess access,
        Guid teacherUserId,
        List<SessionCommentDto> replies,
        User? author = null)
    {
        var isAuthor = comment.UserId == viewer.UserId;
        // A new comment has no loaded author navigation; the caller passes the author instead of attaching it.
        var authorUser = comment.User ?? author;
        return new SessionCommentDto(
            comment.CommentId,
            comment.ParentCommentId,
            comment.Content,
            new SessionCommentAuthorDto(
                comment.UserId,
                authorUser?.FullName ?? string.Empty,
                authorUser?.AvatarUrl,
                comment.UserId == teacherUserId ? TeacherRole : StudentRole),
            comment.CreatedAt,
            comment.UpdatedAt,
            IsEdited: comment.UpdatedAt is not null,
            CanEdit: isAuthor && access.CanWrite,
            CanDelete: CanDeleteComment(comment, viewer, access),
            replies);
    }
}
